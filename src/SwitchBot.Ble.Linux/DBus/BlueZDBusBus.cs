using Tmds.DBus.Protocol;

namespace SwitchBot.Ble.Linux.DBus;

/// <summary>
/// <see cref="IBlueZBus"/> over Tmds.DBus.Protocol. Thin: builds method calls, reads replies/signals and converts
/// variants with <see cref="BlueZValues.ToPlain"/>. Covered by the dbus-daemon integration test when available.
/// </summary>
internal sealed class BlueZDBusBus : IBlueZBus
{
    private readonly string? _address;
    private readonly List<IDisposable> _subscriptions = new();
    private DBusConnection? _connection;
    private NameOwnerWatcher? _ownerWatcher;
    private CancellationTokenRegistration _ownerLost;

    /// <param name="address">D-Bus address; null = system bus.</param>
    public BlueZDBusBus(string? address) => _address = address;

    private DBusConnection Connection => _connection ?? throw new InvalidOperationException("Not connected.");

    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        var address = _address ?? DBusAddress.System ?? throw new InvalidOperationException("The system bus address is unknown.");
        _connection = new DBusConnection(address);
        await _connection.ConnectAsync().AsTask().WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task SubscribeAsync(IBlueZSignalHandler handler, CancellationToken cancellationToken)
    {
        var c = Connection;
        _subscriptions.Add(await c.AddMatchAsync(
            new MatchRule { Type = MessageType.Signal, Sender = BlueZNames.Service, Interface = BlueZNames.ObjectManager, Member = "InterfacesAdded" },
            static (Message m, object? _) =>
            {
                var r = m.GetBodyReader();
                var path = r.ReadObjectPathAsString();
                return (path, ReadInterfaces(ref r));
            },
            n => Guard(n, v => handler.OnInterfacesAdded(v.path, v.Item2)),
            emitOnCapturedContext: false).ConfigureAwait(false));

        _subscriptions.Add(await c.AddMatchAsync(
            new MatchRule { Type = MessageType.Signal, Sender = BlueZNames.Service, Interface = BlueZNames.ObjectManager, Member = "InterfacesRemoved" },
            static (Message m, object? _) =>
            {
                var r = m.GetBodyReader();
                var path = r.ReadObjectPathAsString();
                return (path, (IReadOnlyList<string>)r.ReadArrayOfString());
            },
            n => Guard(n, v => handler.OnInterfacesRemoved(v.path, v.Item2)),
            emitOnCapturedContext: false).ConfigureAwait(false));

        _subscriptions.Add(await c.AddMatchAsync(
            new MatchRule { Type = MessageType.Signal, Sender = BlueZNames.Service, Interface = BlueZNames.Properties, Member = "PropertiesChanged", PathNamespace = "/org/bluez" },
            static (Message m, object? _) =>
            {
                var path = m.PathAsString ?? "";
                var r = m.GetBodyReader();
                var iface = r.ReadString();
                return (path, iface, ToPlain(r.ReadDictionaryOfStringToVariantValue()));
            },
            n => Guard(n, v => handler.OnPropertiesChanged(v.path, v.iface, v.Item3)),
            emitOnCapturedContext: false).ConfigureAwait(false));

        _ownerWatcher = await c.WatchNameOwnerAsync(BlueZNames.Service).ConfigureAwait(false);
        var owner = _ownerWatcher.GetCurrentOwner();
        if (owner is not null)
            _ownerLost = _ownerWatcher.GetOwnerChangedCancellationToken(owner)
                .Register(() => handler.OnDisconnected("bluetoothd (org.bluez) left the system bus."));

        _ = c.DisconnectedAsync().ContinueWith(
            t => handler.OnDisconnected($"D-Bus connection closed: {t.Result?.Message ?? "disposed"}"),
            CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
    }

    public Task<IReadOnlyList<BlueZObject>> GetManagedObjectsAsync(CancellationToken cancellationToken)
        => Call(Connection.CallMethodAsync(
            CreateCall("/", BlueZNames.ObjectManager, "GetManagedObjects"),
            static (Message m, object? _) =>
            {
                var r = m.GetBodyReader();
                var list = new List<BlueZObject>();
                ArrayEnd end = r.ReadDictionaryStart();
                while (r.HasNext(end))
                {
                    var path = r.ReadObjectPathAsString();
                    list.Add(new BlueZObject(path, ReadInterfaces(ref r)));
                }
                return (IReadOnlyList<BlueZObject>)list;
            }), cancellationToken);

    public Task SetDiscoveryFilterAsync(string adapterPath, IReadOnlyDictionary<string, object> filter, CancellationToken cancellationToken)
        => Call(Connection.CallMethodAsync(CreateSetDiscoveryFilter(adapterPath, filter)), cancellationToken);

    public Task StartDiscoveryAsync(string adapterPath, CancellationToken cancellationToken)
        => Call(Connection.CallMethodAsync(CreateCall(adapterPath, BlueZNames.Adapter1, "StartDiscovery")), cancellationToken);

    public Task StopDiscoveryAsync(string adapterPath, CancellationToken cancellationToken)
        => Call(Connection.CallMethodAsync(CreateCall(adapterPath, BlueZNames.Adapter1, "StopDiscovery")), cancellationToken);

    public Task RemoveDeviceAsync(string adapterPath, string devicePath, CancellationToken cancellationToken)
        => Call(Connection.CallMethodAsync(CreateRemoveDevice(adapterPath, devicePath)), cancellationToken);

    public ValueTask DisposeAsync()
    {
        _ownerLost.Dispose();
        foreach (var s in _subscriptions) s.Dispose();
        _subscriptions.Clear();
        _ownerWatcher?.Dispose();
        _connection?.Dispose();
        _connection = null;
        return ValueTask.CompletedTask;
    }

    // ---- message building (non-async: MessageWriter is a ref struct) ----

    private MessageBuffer CreateCall(string path, string @interface, string member)
    {
        using var w = Connection.GetMessageWriter();
        w.WriteMethodCallHeader(BlueZNames.Service, path, @interface, member, null, MessageFlags.None);
        return w.CreateMessage();
    }

    private MessageBuffer CreateSetDiscoveryFilter(string adapterPath, IReadOnlyDictionary<string, object> filter)
    {
        using var w = Connection.GetMessageWriter();
        w.WriteMethodCallHeader(BlueZNames.Service, adapterPath, BlueZNames.Adapter1, "SetDiscoveryFilter", "a{sv}", MessageFlags.None);
        w.WriteDictionary(filter.Select(kv => new KeyValuePair<string, VariantValue>(kv.Key, BlueZValues.ToVariant(kv.Value))));
        return w.CreateMessage();
    }

    private MessageBuffer CreateRemoveDevice(string adapterPath, string devicePath)
    {
        using var w = Connection.GetMessageWriter();
        w.WriteMethodCallHeader(BlueZNames.Service, adapterPath, BlueZNames.Adapter1, "RemoveDevice", "o", MessageFlags.None);
        w.WriteObjectPath(devicePath);
        return w.CreateMessage();
    }

    // ---- reading ----

    private static Dictionary<string, IReadOnlyDictionary<string, object?>> ReadInterfaces(ref Reader r)
    {
        var result = new Dictionary<string, IReadOnlyDictionary<string, object?>>();
        ArrayEnd end = r.ReadDictionaryStart();
        while (r.HasNext(end))
        {
            var name = r.ReadString();
            result[name] = ToPlain(r.ReadDictionaryOfStringToVariantValue());
        }
        return result;
    }

    private static Dictionary<string, object?> ToPlain(Dictionary<string, VariantValue> props)
    {
        var d = new Dictionary<string, object?>(props.Count);
        foreach (var (k, v) in props) d[k] = BlueZValues.ToPlain(v);
        return d;
    }

    private static void Guard<T>(Notification<T> n, Action<T> action)
    {
        if (!n.HasValue) return;
        try { action(n.Value); }
        catch { /* a handler bug must not tear down the D-Bus subscription */ }
    }

    private static async Task Call(Task task, CancellationToken ct)
    {
        try { await task.WaitAsync(ct).ConfigureAwait(false); }
        catch (DBusErrorReplyException ex) { throw new BlueZException(ex.ErrorName, ex.ErrorMessage, ex); }
    }

    private static async Task<T> Call<T>(Task<T> task, CancellationToken ct)
    {
        try { return await task.WaitAsync(ct).ConfigureAwait(false); }
        catch (DBusErrorReplyException ex) { throw new BlueZException(ex.ErrorName, ex.ErrorMessage, ex); }
    }
}
