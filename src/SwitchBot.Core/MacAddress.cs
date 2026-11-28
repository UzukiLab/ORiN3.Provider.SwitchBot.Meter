using SwitchBot.Ble;

namespace SwitchBot.Core;

/// <summary>
/// 48-bit MAC address of a meter (random static address; review D6).
/// Accepts "AA:BB:CC:DD:EE:FF", "aa-bb-cc-dd-ee-ff" and "aabbccddeeff" (any case, surrounding blanks ignored).
/// Mixed separators are rejected. Canonical text form is upper case with colons.
/// </summary>
public readonly record struct MacAddress
{
    public MacAddress(ulong value)
    {
        if (value > BleAddress.MaxValue) throw new ArgumentOutOfRangeException(nameof(value), "MAC addresses are 48 bits.");
        Value = value;
    }

    /// <summary>Numeric value, first octet in the most significant byte.</summary>
    public ulong Value { get; }

    public static MacAddress FromBytes(ReadOnlySpan<byte> sixBytes)
    {
        if (sixBytes.Length < 6) throw new ArgumentException("Need 6 bytes.", nameof(sixBytes));
        ulong v = 0;
        for (int i = 0; i < 6; i++) v = (v << 8) | sixBytes[i];
        return new MacAddress(v);
    }

    public static MacAddress Parse(string text)
        => TryParse(text, out var mac) ? mac : throw new FormatException($"Invalid MAC address: '{text}'. Use AA:BB:CC:DD:EE:FF, AA-BB-CC-DD-EE-FF or AABBCCDDEEFF.");

    public static bool TryParse(string? text, out MacAddress mac)
    {
        mac = default;
        if (text is null) return false;
        var s = text.AsSpan().Trim();
        char sep;
        if (s.Length == 12) sep = '\0';
        else if (s.Length == 17 && (s[2] == ':' || s[2] == '-')) sep = s[2];
        else return false;

        ulong v = 0;
        int pos = 0;
        for (int octet = 0; octet < 6; octet++)
        {
            if (sep != '\0' && octet > 0)
            {
                if (s[pos] != sep) return false;
                pos++;
            }
            int hi = HexValue(s[pos]), lo = HexValue(s[pos + 1]);
            if (hi < 0 || lo < 0) return false;
            v = (v << 8) | (uint)(hi << 4 | lo);
            pos += 2;
        }
        mac = new MacAddress(v);
        return true;
    }

    private static int HexValue(char c) => c switch
    {
        >= '0' and <= '9' => c - '0',
        >= 'a' and <= 'f' => c - 'a' + 10,
        >= 'A' and <= 'F' => c - 'A' + 10,
        _ => -1,
    };

    public override string ToString() => BleAddress.Format(Value);
}
