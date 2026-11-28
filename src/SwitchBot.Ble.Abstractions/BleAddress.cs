namespace SwitchBot.Ble;

/// <summary>48-bit Bluetooth device address helpers shared by all backends.</summary>
public static class BleAddress
{
    public const ulong MaxValue = 0xFFFF_FFFF_FFFFUL;

    /// <summary>Canonical form used everywhere: upper case, colon separated, most significant octet first ("E4:56:78:9A:BC:DE").</summary>
    public static string Format(ulong address)
    {
        if (address > MaxValue) throw new ArgumentOutOfRangeException(nameof(address), "Bluetooth addresses are 48 bits.");
        Span<char> buf = stackalloc char[17];
        for (int i = 0; i < 6; i++)
        {
            byte b = (byte)(address >> (8 * (5 - i)));
            buf[i * 3] = HexDigit(b >> 4);
            buf[i * 3 + 1] = HexDigit(b & 0xF);
            if (i < 5) buf[i * 3 + 2] = ':';
        }
        return new string(buf);
    }

    private static char HexDigit(int v) => (char)(v < 10 ? '0' + v : 'A' + v - 10);
}
