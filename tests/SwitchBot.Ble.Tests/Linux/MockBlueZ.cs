using System.Collections.Concurrent;
using Tmds.DBus.Protocol;

namespace SwitchBot.Ble.Tests.Linux;

/// <summary>Minimal org.bluez on a private bus: ObjectManager on "/", Adapter1 on /org/bluez/hci0, and signal emitters.</summary>
internal sealed class MockBlueZ : IAsyncDisposable
{
    private readonly DBusConnection _conn;

    private MockBlueZ(DBusConnection conn) => _conn = conn;

    public ConcurrentQueue<string> Calls { get; } = new();
    public ConcurrentQueue<Dictionary<string, object?>> Filters { get; } = new();
    public ConcurrentQueue<string> RemovedDevices { get; } = new();
    public string? StartDiscoveryError { get; set; }

    public static async Task<MockBlueZ> StartAsync(string address)
    {
        var conn = new DBusConnection(address);
        await conn.ConnectAsync();
        var mock = new MockBlueZ(conn);
        conn.AddMethodHandlers(new IPathMethodHandler[] { new RootHandler(mock), new AdapterHandler(mock) });
        await conn.RequestNameAsync("org.bluez", RequestNameOptions.Default);
        return mock;
    }

    // ---- signals ----

    public void EmitInterfacesAdded(string path, string iface, Dictionary<string, VariantValue> props)
    {
        using var w = _conn.GetMessageWriter();
        w.WriteSignalHeader(null, "/", "org.freedesktop.DBus.ObjectManager", "InterfacesAdded", "oa{sa{sv}}");
        w.WriteObjectPath(path);
        var d = w.WriteDictionaryStart();
        w.WriteDictionaryEntryStart();
        w.WriteString(iface);
        w.WriteDictionary(props);
        w.WriteDictionaryEnd(d);
        _conn.TrySendMessage(w.CreateMessage());
    }

    public void EmitInterfacesRemoved(string path, params string[] ifaces)
    {
        using var w = _conn.GetMessageWriter();
        w.WriteSignalHeader(null, "/", "org.freedesktop.DBus.ObjectManager", "InterfacesRemoved", "oas");
        w.WriteObjectPath(path);
        w.WriteArray(ifaces);
        _conn.TrySendMessage(w.CreateMessage());
    }

    public void EmitPropertiesChanged(string path, string iface, Dictionary<string, VariantValue> changed)
    {
        using var w = _conn.GetMessageWriter();
        w.WriteSignalHeader(null, path, "org.freedesktop.DBus.Properties", "PropertiesChanged", "sa{sv}as");
        w.WriteString(iface);
        w.WriteDictionary(changed);
        w.WriteArray(Array.Empty<string>());
        _conn.TrySendMessage(w.CreateMessage());
    }

    public static VariantValue Mfg(ushort company, byte[] data)
        => new Dict<ushort, VariantValue> { [company] = VariantValue.Array(data) }.AsVariantValue();

    public static VariantValue Svc(string uuid, byte[] data)
        => new Dict<string, VariantValue> { [uuid] = VariantValue.Array(data) }.AsVariantValue();

    public ValueTask DisposeAsync()
    {
        _conn.Dispose();
        return ValueTask.CompletedTask;
    }

    private sealed class RootHandler : IPathMethodHandler
    {
        private readonly MockBlueZ _m;
        public RootHandler(MockBlueZ m) => _m = m;
        public string Path => "/";
        public bool HandlesChildPaths => false;

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            if (context.Request.InterfaceAsString == "org.freedesktop.DBus.ObjectManager" && context.Request.MemberAsString == "GetManagedObjects")
            {
                _m.Calls.Enqueue("GetManagedObjects");
                var w = context.CreateReplyWriter("a{oa{sa{sv}}}");
                var outer = w.WriteDictionaryStart();
                WriteObject(ref w, BZ.Hci0, "org.bluez.Adapter1", new Dictionary<string, VariantValue>
                {
                    ["Address"] = "00:1A:7D:DA:71:13",
                    ["Powered"] = true,
                    ["Discovering"] = false,
                });
                WriteObject(ref w, BZ.TPath, "org.bluez.Device1", new Dictionary<string, VariantValue>
                {
                    ["Address"] = "C1:23:45:67:89:AB",
                    ["Paired"] = false,
                    ["Connected"] = false,
                    ["RSSI"] = VariantValue.Int16(-70),
                    ["ManufacturerData"] = Mfg(0x0969, BZ.TMfg),
                });
                w.WriteDictionaryEnd(outer);
                context.Reply(w.CreateMessage());
                w.Dispose();
            }
            else context.ReplyUnknownMethodError();
            return default;
        }

        private static void WriteObject(ref MessageWriter w, string path, string iface, Dictionary<string, VariantValue> props)
        {
            w.WriteDictionaryEntryStart();
            w.WriteObjectPath(path);
            var inner = w.WriteDictionaryStart();
            w.WriteDictionaryEntryStart();
            w.WriteString(iface);
            w.WriteDictionary(props);
            w.WriteDictionaryEnd(inner);
        }
    }

    private sealed class AdapterHandler : IPathMethodHandler
    {
        private readonly MockBlueZ _m;
        public AdapterHandler(MockBlueZ m) => _m = m;
        public string Path => BZ.Hci0;
        public bool HandlesChildPaths => false;

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            var member = context.Request.MemberAsString ?? "";
            if (context.Request.InterfaceAsString != "org.bluez.Adapter1") { context.ReplyUnknownMethodError(); return default; }
            _m.Calls.Enqueue(member);
            switch (member)
            {
                case "SetDiscoveryFilter":
                {
                    var r = context.Request.GetBodyReader();
                    var raw = r.ReadDictionaryOfStringToVariantValue();
                    _m.Filters.Enqueue(raw.ToDictionary(kv => kv.Key, kv => SwitchBot.Ble.Linux.BlueZValues.ToPlain(kv.Value)));
                    break;
                }
                case "StartDiscovery" when _m.StartDiscoveryError is { } err:
                    context.ReplyError(err, "mock error");
                    return default;
                case "RemoveDevice":
                {
                    var r = context.Request.GetBodyReader();
                    _m.RemovedDevices.Enqueue(r.ReadObjectPathAsString());
                    break;
                }
            }
            using var w = context.CreateReplyWriter(null);
            context.Reply(w.CreateMessage());
            return default;
        }
    }
}
