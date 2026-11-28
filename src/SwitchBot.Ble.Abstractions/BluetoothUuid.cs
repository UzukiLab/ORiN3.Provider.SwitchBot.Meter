namespace SwitchBot.Ble;

/// <summary>Bluetooth base-UUID helpers (0000xxxx-0000-1000-8000-00805F9B34FB).</summary>
public static class BluetoothUuid
{
    private static readonly Guid Base = new("00000000-0000-1000-8000-00805f9b34fb");

    public static Guid FromShort(uint shortUuid)
    {
        Span<byte> b = stackalloc byte[16];
        Base.TryWriteBytes(b);
        // Guid byte layout: first field (Data1) is little endian.
        BitConverter.TryWriteBytes(b[..4], shortUuid);
        return new Guid(b);
    }

    /// <summary>Returns true when <paramref name="uuid"/> is a 16/32-bit UUID on the base UUID.</summary>
    public static bool TryGetShort(Guid uuid, out uint shortUuid)
    {
        Span<byte> b = stackalloc byte[16];
        Span<byte> baseBytes = stackalloc byte[16];
        uuid.TryWriteBytes(b);
        Base.TryWriteBytes(baseBytes);
        shortUuid = BitConverter.ToUInt32(b[..4]);
        return b[4..].SequenceEqual(baseBytes[4..]);
    }
}
