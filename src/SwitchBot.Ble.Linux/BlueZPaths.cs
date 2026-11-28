namespace SwitchBot.Ble.Linux;

/// <summary>BlueZ object path and address helpers (pure).</summary>
public static class BlueZPaths
{
    /// <summary>"/org/bluez/hci0" → "hci0".</summary>
    public static string AdapterName(string adapterPath)
    {
        int i = adapterPath.LastIndexOf('/');
        return i >= 0 ? adapterPath[(i + 1)..] : adapterPath;
    }

    /// <summary>True when <paramref name="path"/> is a device object directly under the adapter ("…/hci0/dev_XX_…").</summary>
    public static bool IsDeviceOf(string adapterPath, string path)
        => path.Length > adapterPath.Length + 1
           && path.StartsWith(adapterPath, StringComparison.Ordinal)
           && path[adapterPath.Length] == '/'
           && path.IndexOf('/', adapterPath.Length + 1) < 0
           && path.AsSpan(adapterPath.Length + 1).StartsWith("dev_");

    /// <summary>"/org/bluez/hci0/dev_C1_23_45_67_89_AB" → 0xC123456789AB.</summary>
    public static bool TryParseDeviceAddress(string path, out ulong address)
    {
        address = 0;
        int i = path.LastIndexOf('/');
        if (i < 0) return false;
        var seg = path.AsSpan(i + 1);
        if (!seg.StartsWith("dev_")) return false;
        return TryParseHexOctets(seg[4..], '_', out address);
    }

    /// <summary>Device1.Address "C1:23:45:67:89:AB" (any case) → 0xC123456789AB.</summary>
    public static bool TryParseAddress(string? text, out ulong address)
    {
        address = 0;
        return text is not null && TryParseHexOctets(text, ':', out address);
    }

    private static bool TryParseHexOctets(ReadOnlySpan<char> s, char sep, out ulong value)
    {
        value = 0;
        if (s.Length != 17) return false;
        ulong v = 0;
        for (int octet = 0; octet < 6; octet++)
        {
            int p = octet * 3;
            if (octet > 0 && s[p - 1] != sep) return false;
            int hi = Hex(s[p]), lo = Hex(s[p + 1]);
            if (hi < 0 || lo < 0) return false;
            v = (v << 8) | (uint)(hi << 4 | lo);
        }
        value = v;
        return true;
    }

    private static int Hex(char c) => c switch
    {
        >= '0' and <= '9' => c - '0',
        >= 'a' and <= 'f' => c - 'a' + 10,
        >= 'A' and <= 'F' => c - 'A' + 10,
        _ => -1,
    };
}
