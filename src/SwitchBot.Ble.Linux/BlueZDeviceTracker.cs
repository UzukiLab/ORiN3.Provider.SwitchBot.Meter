namespace SwitchBot.Ble.Linux;

/// <summary>
/// Turns Device1 signals of one adapter into <see cref="BleAdvertisement"/> reports (pure, not thread-safe).
/// Rules (設計書 7章, review D9):
/// <list type="bullet">
/// <item>Only what the signal carries is reported; BlueZ's cached properties are never re-sent. With
/// DuplicateData=true BlueZ re-emits ManufacturerData/ServiceData for every received packet.</item>
/// <item>ManufacturerData in the signal → a normal report (ServiceData added if it came in the same signal).</item>
/// <item>ServiceData only → a report with <see cref="BleAdvertisement.IsScanResponse"/> = true (scan response equivalent).</item>
/// <item>RSSI only → no report; the value is remembered and used when the next report has no RSSI of its own.</item>
/// </list>
/// </summary>
public sealed class BlueZDeviceTracker
{
    private sealed class Device
    {
        public ulong Address;
        public short? Rssi;
    }

    private readonly string _adapterPath;
    private readonly Dictionary<string, Device> _devices = new(StringComparer.Ordinal);

    public BlueZDeviceTracker(string adapterPath) => _adapterPath = adapterPath;

    public int TrackedCount => _devices.Count;

    public BleAdvertisement? OnInterfacesAdded(string path, IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> interfaces, DateTime nowUtc)
    {
        if (!BlueZPaths.IsDeviceOf(_adapterPath, path)) return null;
        if (!interfaces.TryGetValue(BlueZNames.Device1, out var props)) return null;
        var d = GetOrCreate(path, props);
        return d is null ? null : Apply(d, props, nowUtc);
    }

    public BleAdvertisement? OnPropertiesChanged(string path, string @interface, IReadOnlyDictionary<string, object?> changed, DateTime nowUtc)
    {
        if (@interface != BlueZNames.Device1 || !BlueZPaths.IsDeviceOf(_adapterPath, path)) return null;
        var d = GetOrCreate(path, changed);
        return d is null ? null : Apply(d, changed, nowUtc);
    }

    public void OnInterfacesRemoved(string path, IReadOnlyList<string> interfaces)
    {
        if (interfaces.Contains(BlueZNames.Device1)) _devices.Remove(path);
    }

    public void Reset() => _devices.Clear();

    private Device? GetOrCreate(string path, IReadOnlyDictionary<string, object?> props)
    {
        if (_devices.TryGetValue(path, out var d)) return d;
        ulong address;
        if (!(props.TryGetValue("Address", out var a) && BlueZPaths.TryParseAddress(a as string, out address))
            && !BlueZPaths.TryParseDeviceAddress(path, out address))
            return null;
        d = new Device { Address = address };
        _devices[path] = d;
        return d;
    }

    private static BleAdvertisement? Apply(Device d, IReadOnlyDictionary<string, object?> props, DateTime nowUtc)
    {
        if (props.TryGetValue("RSSI", out var r))
        {
            var rssi = ToShort(r);
            if (rssi is not null) d.Rssi = rssi;
        }
        var mfg = props.TryGetValue("ManufacturerData", out var m) ? ReadManufacturer(m) : null;
        var svc = props.TryGetValue("ServiceData", out var s) ? ReadService(s) : null;
        if (mfg is null && svc is null) return null;
        return new BleAdvertisement
        {
            TimestampUtc = nowUtc,
            Address = d.Address,
            Rssi = d.Rssi,
            IsScanResponse = mfg is null,
            ManufacturerData = mfg ?? new Dictionary<ushort, byte[]>(),
            ServiceData = svc ?? new Dictionary<Guid, byte[]>(),
            ScanMode = BleScanMode.Active,
        };
    }

    private static short? ToShort(object? v) => v switch
    {
        short s => s,
        int i when i >= short.MinValue && i <= short.MaxValue => (short)i,
        sbyte sb => sb,
        _ => null,
    };

    private static Dictionary<ushort, byte[]>? ReadManufacturer(object? value)
    {
        if (value is not IReadOnlyDictionary<object, object?> dict) return null;
        var result = new Dictionary<ushort, byte[]>();
        foreach (var (k, v) in dict)
            if (k is ushort id && v is byte[] data) result[id] = data;
        return result;
    }

    private static Dictionary<Guid, byte[]>? ReadService(object? value)
    {
        if (value is not IReadOnlyDictionary<object, object?> dict) return null;
        var result = new Dictionary<Guid, byte[]>();
        foreach (var (k, v) in dict)
            if (k is string uuid && Guid.TryParse(uuid, out var g) && v is byte[] data) result[g] = data;
        return result;
    }
}
