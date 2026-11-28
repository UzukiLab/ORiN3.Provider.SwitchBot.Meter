using SwitchBot.Ble.Linux;

namespace SwitchBot.Ble.Tests.Linux;

/// <summary>Plain-value BlueZ objects as IBlueZBus delivers them (after D-Bus variant conversion).</summary>
internal static class BZ
{
    public const string Hci0 = "/org/bluez/hci0";
    public const string Hci1 = "/org/bluez/hci1";
    public const string TPath = "/org/bluez/hci0/dev_C1_23_45_67_89_AB";
    public const string WPath = "/org/bluez/hci0/dev_E4_56_78_9A_BC_DE";
    public const ulong TAddr = 0xC123456789AB;
    public const ulong WAddr = 0xE456789ABCDE;
    public const string FD3D = "0000fd3d-0000-1000-8000-00805f9b34fb";

    public static readonly byte[] TMfg = Hex.Bytes("C1 23 45 67 89 AB 24 03 09 94 30");
    public static readonly byte[] WMfg = Hex.Bytes("E4 56 78 9A BC DE 5C 0A 06 8C 4B 00");
    public static readonly byte[] TSvc = Hex.Bytes("54 00 64 09 94 30");
    public static readonly byte[] WSvc = Hex.Bytes("77 80 60");

    public static Dictionary<string, object?> Props(params (string Key, object? Value)[] kv)
        => kv.ToDictionary(p => p.Key, p => p.Value);

    public static Dictionary<object, object?> Mfg(ushort company, byte[] data) => new() { [company] = data };

    public static Dictionary<object, object?> Svc(string uuid, byte[] data) => new() { [uuid] = data };

    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> Ifaces(params (string Name, Dictionary<string, object?> Props)[] items)
        => items.ToDictionary(i => i.Name, i => (IReadOnlyDictionary<string, object?>)i.Props);

    public static BlueZObject Adapter(string path, bool powered = true, bool discovering = false)
        => new(path, Ifaces((BlueZNames.Adapter1, Props(("Address", "00:1A:7D:DA:71:13"), ("Powered", powered), ("Discovering", discovering)))));

    public static BlueZObject Device(string path, string address, bool paired = false, bool connected = false,
        Dictionary<object, object?>? mfg = null, Dictionary<object, object?>? svc = null)
    {
        var p = Props(("Address", address), ("AddressType", "random"), ("Paired", paired), ("Connected", connected), ("RSSI", (short)-70));
        if (mfg is not null) p["ManufacturerData"] = mfg;
        if (svc is not null) p["ServiceData"] = svc;
        return new BlueZObject(path, Ifaces((BlueZNames.Device1, p)));
    }
}
