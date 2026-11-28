namespace SwitchBot.Ble.Windows;

/// <summary>Pure conversion of a WinRT report into the OS neutral <see cref="BleAdvertisement"/> (設計書 7章).</summary>
public static class WinRtReportMapper
{
    /// <summary>HCI "RSSI not available".</summary>
    public const short RssiNotAvailable = 127;

    /// <summary>
    /// Windows delivers ADV_IND and SCAN_RSP as separate reports; each becomes one <see cref="BleAdvertisement"/>
    /// (Core pairs them per MAC, no time window). Manufacturer data of a scan-response report is dropped:
    /// readings must come from the advertisement only, so that a scan response never counts as a measurement
    /// (設計書 3.1) even if Windows merged the ADV payload into the SCAN_RSP report (【未確認】).
    /// </summary>
    public static BleAdvertisement ToAdvertisement(WinRawAdvertisement raw, BleScanMode mode)
    {
        ArgumentNullException.ThrowIfNull(raw);
        AdvertisingDataParser.Collect(raw.Sections, out var manufacturer, out var service);
        bool isScanResponse = raw.Kind == WinAdvertisementKind.ScanResponse;
        if (isScanResponse) manufacturer.Clear();
        return new BleAdvertisement
        {
            Address = raw.Address & BleAddress.MaxValue,
            Rssi = raw.Rssi == RssiNotAvailable ? null : raw.Rssi,
            TimestampUtc = raw.Timestamp.UtcDateTime,
            IsScanResponse = isScanResponse,
            ManufacturerData = manufacturer,
            ServiceData = service,
            ScanMode = mode,
        };
    }
}
