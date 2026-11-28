namespace SwitchBot.Ble;

/// <summary>
/// One advertising report as delivered by a backend, normalised across OSes.
/// Windows delivers ADV_IND and SCAN_RSP as separate reports (IsScanResponse distinguishes them);
/// BlueZ delivers property changes, which the Linux backend maps to reports (see BlueZ backend notes).
/// Manufacturer data payloads exclude the 2-byte company id; service data payloads exclude the UUID.
/// </summary>
public sealed class BleAdvertisement
{
    private static readonly IReadOnlyDictionary<ushort, byte[]> EmptyManufacturer = new Dictionary<ushort, byte[]>();
    private static readonly IReadOnlyDictionary<Guid, byte[]> EmptyService = new Dictionary<Guid, byte[]>();

    /// <summary>Time the backend received/processed the report, always <see cref="DateTimeKind.Utc"/> (review D15).</summary>
    public DateTime TimestampUtc { get; init; }

    /// <summary>48-bit device address, most significant octet first.</summary>
    public ulong Address { get; init; }

    /// <summary>Canonical "AA:BB:CC:DD:EE:FF" form of <see cref="Address"/>.</summary>
    public string AddressText => BleAddress.Format(Address);

    /// <summary>RSSI in dBm, or null when the backend did not report one with this packet.</summary>
    public short? Rssi { get; init; }

    /// <summary>True when the report is a scan response (SCAN_RSP). Only knowable on Windows; BlueZ reports
    /// "service-data-only" updates with this flag set as a best-effort equivalent.</summary>
    public bool IsScanResponse { get; init; }

    /// <summary>Manufacturer specific data keyed by company id (e.g. 0x0969 = Woan Technology / SwitchBot).</summary>
    public IReadOnlyDictionary<ushort, byte[]> ManufacturerData { get; init; } = EmptyManufacturer;

    /// <summary>Service data keyed by full 128-bit UUID (16-bit UUIDs expanded with the Bluetooth base UUID).</summary>
    public IReadOnlyDictionary<Guid, byte[]> ServiceData { get; init; } = EmptyService;

    /// <summary>The scan mode the backend was in when this report was received (diagnostics).</summary>
    public BleScanMode ScanMode { get; init; }
}
