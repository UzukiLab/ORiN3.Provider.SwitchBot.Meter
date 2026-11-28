namespace SwitchBot.Ble.Linux;

/// <summary>Result of <see cref="BlueZObjects.SelectAdapter"/>.</summary>
public readonly record struct AdapterSelection(bool Found, string Path, bool Powered, string Reason);

/// <summary>Decisions over the GetManagedObjects result (pure).</summary>
public static class BlueZObjects
{
    private static readonly string[] SwitchBotServiceUuids =
    {
        "0000fd3d-0000-1000-8000-00805f9b34fb",
        "00000d00-0000-1000-8000-00805f9b34fb",
    };

    /// <summary>Named adapter ("hci1"), or the first adapter by path when the name is null/empty (review D19).</summary>
    public static AdapterSelection SelectAdapter(IEnumerable<BlueZObject> objects, string? adapterName)
    {
        var adapters = objects.Where(o => o.Interfaces.ContainsKey(BlueZNames.Adapter1))
                              .OrderBy(o => o.Path, StringComparer.Ordinal)
                              .ToList();
        BlueZObject? chosen = string.IsNullOrEmpty(adapterName)
            ? adapters.FirstOrDefault()
            : adapters.FirstOrDefault(a => BlueZPaths.AdapterName(a.Path) == adapterName);
        if (chosen is null)
        {
            string reason = string.IsNullOrEmpty(adapterName)
                ? "No Bluetooth adapter found (BlueZ reports no org.bluez.Adapter1)."
                : $"Bluetooth adapter '{adapterName}' not found.";
            return new AdapterSelection(false, "", false, reason);
        }
        bool powered = chosen.Interfaces[BlueZNames.Adapter1].TryGetValue("Powered", out var p) && p is true;
        return new AdapterSelection(true, chosen.Path, powered, "OK");
    }

    /// <summary>
    /// Cached SwitchBot device objects under the adapter that are neither paired nor connected. Removing them at start
    /// makes BlueZ create fresh objects, so stale cached properties are never mistaken for new data (review D9).
    /// Other people's devices (non SwitchBot) and paired/connected ones are left alone.
    /// </summary>
    public static IReadOnlyList<string> CachedSwitchBotDevices(IEnumerable<BlueZObject> objects, string adapterPath)
    {
        var list = new List<string>();
        foreach (var o in objects)
        {
            if (!BlueZPaths.IsDeviceOf(adapterPath, o.Path)) continue;
            if (!o.Interfaces.TryGetValue(BlueZNames.Device1, out var props)) continue;
            if (props.TryGetValue("Paired", out var paired) && paired is true) continue;
            if (props.TryGetValue("Connected", out var connected) && connected is true) continue;
            if (IsSwitchBot(props)) list.Add(o.Path);
        }
        return list;
    }

    private static bool IsSwitchBot(IReadOnlyDictionary<string, object?> props)
    {
        if (props.TryGetValue("ManufacturerData", out var m) && m is IReadOnlyDictionary<object, object?> md
            && md.Keys.Any(k => k is ushort id && id == 0x0969))
            return true;
        if (props.TryGetValue("ServiceData", out var s) && s is IReadOnlyDictionary<object, object?> sd
            && sd.Keys.Any(k => k is string u && SwitchBotServiceUuids.Contains(u, StringComparer.OrdinalIgnoreCase)))
            return true;
        return false;
    }
}
