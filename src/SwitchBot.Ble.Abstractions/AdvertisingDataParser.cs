namespace SwitchBot.Ble;

/// <summary>One AD structure (Bluetooth Core Spec Vol 3 Part C §11): AD type and its data (length byte and type removed).</summary>
public readonly record struct AdSection(byte Type, byte[] Data);

/// <summary>
/// Splits raw advertising data into AD structures and extracts manufacturer specific data and service data
/// in the normalised form of <see cref="BleAdvertisement"/>. Used by backends whose OS API hands out raw
/// sections (WinRT <c>DataSections</c>). Pure function, no OS dependency.
/// </summary>
public static class AdvertisingDataParser
{
    public const byte TypeServiceData16 = 0x16;
    public const byte TypeServiceData32 = 0x20;
    public const byte TypeServiceData128 = 0x21;
    public const byte TypeManufacturerSpecific = 0xFF;

    /// <summary>Splits "len, type, data[len-1]" structures. A zero length ends the data (padding);
    /// a structure running past the end is dropped.</summary>
    public static IReadOnlyList<AdSection> SplitSections(ReadOnlySpan<byte> raw)
    {
        var list = new List<AdSection>();
        int pos = 0;
        while (pos < raw.Length)
        {
            int len = raw[pos];
            if (len == 0) break;
            if (pos + 1 + len > raw.Length) break;
            list.Add(new AdSection(raw[pos + 1], raw.Slice(pos + 2, len - 1).ToArray()));
            pos += 1 + len;
        }
        return list;
    }

    /// <summary>
    /// Manufacturer data is keyed by the little-endian company id and excludes it; service data is keyed by the
    /// full 128-bit UUID (16/32-bit UUIDs expanded with the Bluetooth base UUID) and excludes the UUID bytes.
    /// Structures too short to hold their id are ignored; for duplicate keys the first occurrence wins.
    /// </summary>
    public static void Collect(IEnumerable<AdSection> sections, out Dictionary<ushort, byte[]> manufacturer, out Dictionary<Guid, byte[]> service)
    {
        ArgumentNullException.ThrowIfNull(sections);
        manufacturer = new Dictionary<ushort, byte[]>();
        service = new Dictionary<Guid, byte[]>();
        foreach (var s in sections)
        {
            var d = s.Data ?? Array.Empty<byte>();
            switch (s.Type)
            {
                case TypeManufacturerSpecific when d.Length >= 2:
                    manufacturer.TryAdd((ushort)(d[0] | (d[1] << 8)), d[2..]);
                    break;
                case TypeServiceData16 when d.Length >= 2:
                    service.TryAdd(BluetoothUuid.FromShort((uint)(d[0] | (d[1] << 8))), d[2..]);
                    break;
                case TypeServiceData32 when d.Length >= 4:
                    service.TryAdd(BluetoothUuid.FromShort(BitConverter.ToUInt32(d, 0)), d[4..]);
                    break;
                case TypeServiceData128 when d.Length >= 16:
                    service.TryAdd(FromLittleEndianUuid128(d.AsSpan(0, 16)), d[16..]);
                    break;
            }
        }
    }

    /// <summary>AD carries 128-bit UUIDs least significant byte first.</summary>
    private static Guid FromLittleEndianUuid128(ReadOnlySpan<byte> le)
    {
        Span<byte> be = stackalloc byte[16];
        for (int i = 0; i < 16; i++) be[i] = le[15 - i];
        return new Guid(be, bigEndian: true);
    }
}
