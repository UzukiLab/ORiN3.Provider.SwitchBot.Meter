namespace SwitchBot.Ble.Linux;

/// <summary>D-Bus names used by the backend.</summary>
public static class BlueZNames
{
    public const string Service = "org.bluez";
    public const string Adapter1 = "org.bluez.Adapter1";
    public const string Device1 = "org.bluez.Device1";
    public const string ObjectManager = "org.freedesktop.DBus.ObjectManager";
    public const string Properties = "org.freedesktop.DBus.Properties";
    public const string ErrorServiceUnknown = "org.freedesktop.DBus.Error.ServiceUnknown";
    public const string ErrorNameHasNoOwner = "org.freedesktop.DBus.Error.NameHasNoOwner";
    public const string ErrorInProgress = "org.bluez.Error.InProgress";
}

/// <summary>One object of <c>GetManagedObjects</c>: path → interface → property → plain value
/// (see <see cref="BlueZValues.ToPlain"/> for the value mapping).</summary>
public sealed record BlueZObject(string Path, IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> Interfaces);

/// <summary>A D-Bus error reply, with its error name (e.g. <c>org.bluez.Error.InProgress</c>).</summary>
public sealed class BlueZException : Exception
{
    public BlueZException(string errorName, string message, Exception? inner = null) : base(message, inner) => ErrorName = errorName;

    public string ErrorName { get; }
}

/// <summary>Receives BlueZ signals. Values are already converted to plain CLR values.</summary>
public interface IBlueZSignalHandler
{
    void OnInterfacesAdded(string path, IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> interfaces);

    void OnInterfacesRemoved(string path, IReadOnlyList<string> interfaces);

    void OnPropertiesChanged(string path, string @interface, IReadOnlyDictionary<string, object?> changed);

    /// <summary>The bus connection closed or bluetoothd left the bus.</summary>
    void OnDisconnected(string reason);
}

/// <summary>
/// The BlueZ operations the backend uses, over plain CLR values. Implemented with Tmds.DBus.Protocol by
/// <c>DBus/BlueZDBusBus</c>; replaced by a fake in unit tests. Errors replied by BlueZ surface as <see cref="BlueZException"/>.
/// </summary>
public interface IBlueZBus : IAsyncDisposable
{
    Task ConnectAsync(CancellationToken cancellationToken);

    /// <summary>Subscribes to InterfacesAdded/Removed, PropertiesChanged (under /org/bluez) and bus/owner loss.
    /// Called before <see cref="GetManagedObjectsAsync"/> so that nothing is missed in between.</summary>
    Task SubscribeAsync(IBlueZSignalHandler handler, CancellationToken cancellationToken);

    Task<IReadOnlyList<BlueZObject>> GetManagedObjectsAsync(CancellationToken cancellationToken);

    /// <summary>Adapter1.SetDiscoveryFilter(a{sv}); values are string, bool, short, ushort, int, uint or string[].</summary>
    Task SetDiscoveryFilterAsync(string adapterPath, IReadOnlyDictionary<string, object> filter, CancellationToken cancellationToken);

    Task StartDiscoveryAsync(string adapterPath, CancellationToken cancellationToken);

    Task StopDiscoveryAsync(string adapterPath, CancellationToken cancellationToken);

    Task RemoveDeviceAsync(string adapterPath, string devicePath, CancellationToken cancellationToken);
}
