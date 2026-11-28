using SwitchBot.Ble.Windows;

namespace SwitchBot.Ble.Tests.Windows;

public class WinRtReportMapperTests
{
    private static readonly ulong TAddress = 0xC123456789AB;

    private static IReadOnlyList<AdSection> Sections(string rawHex) => AdvertisingDataParser.SplitSections(Hex.Bytes(rawHex));

    [Fact]
    public void Advertisement_IsMappedWithManufacturerData_AddressRssiTimeAndMode()
    {
        var t = new DateTimeOffset(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);
        var raw = new WinRawAdvertisement(TAddress, -61, t, WinAdvertisementKind.ConnectableUndirected,
            Sections("02 01 06 0E FF 69 09 C1 23 45 67 89 AB 24 03 09 94 30"));

        var adv = WinRtReportMapper.ToAdvertisement(raw, BleScanMode.Passive);

        Assert.Equal(TAddress, adv.Address);
        Assert.Equal("C1:23:45:67:89:AB", adv.AddressText);
        Assert.Equal((short)-61, adv.Rssi);
        Assert.False(adv.IsScanResponse);
        Assert.Equal(BleScanMode.Passive, adv.ScanMode);
        Assert.Equal(t.UtcDateTime, adv.TimestampUtc);
        Assert.Equal(DateTimeKind.Utc, adv.TimestampUtc.Kind);
        Assert.Equal(Hex.Bytes("C1 23 45 67 89 AB 24 03 09 94 30"), adv.ManufacturerData[0x0969]);
        Assert.Empty(adv.ServiceData);
    }

    [Fact]
    public void ScanResponse_IsFlagged_AndCarriesServiceData()
    {
        var raw = new WinRawAdvertisement(0xE456789ABCDE, -70, DateTimeOffset.UtcNow, WinAdvertisementKind.ScanResponse,
            Sections("06 16 3D FD 77 80 60"));

        var adv = WinRtReportMapper.ToAdvertisement(raw, BleScanMode.Active);

        Assert.True(adv.IsScanResponse);
        Assert.Equal(BleScanMode.Active, adv.ScanMode);
        Assert.Equal(Hex.Bytes("77 80 60"), adv.ServiceData[BluetoothUuid.FromShort(0xFD3D)]);
    }

    [Fact]
    public void ScanResponse_ManufacturerDataIsDropped_SoOnlyAdvertisementsCountAsReadings()
    {
        // Guard against the OS merging ADV payload into the scan-response report (設計書 3.1: a scan response
        // alone must not raise MeasurementReceived). SwitchBot meters never put 0xFF in SCAN_RSP (仕様書 2.1).
        var raw = new WinRawAdvertisement(TAddress, -70, DateTimeOffset.UtcNow, WinAdvertisementKind.ScanResponse,
            Sections("0E FF 69 09 C1 23 45 67 89 AB 24 03 09 94 30 09 16 3D FD 54 00 64 09 94 30"));

        var adv = WinRtReportMapper.ToAdvertisement(raw, BleScanMode.Active);

        Assert.Empty(adv.ManufacturerData);
        Assert.Single(adv.ServiceData);
    }

    [Fact]
    public void Timestamp_WithLocalOffset_IsConvertedToUtc()
    {
        var jst = new DateTimeOffset(2026, 11, 25, 21, 0, 0, TimeSpan.FromHours(9));
        var raw = new WinRawAdvertisement(1, -50, jst, WinAdvertisementKind.ConnectableUndirected, Array.Empty<AdSection>());

        var adv = WinRtReportMapper.ToAdvertisement(raw, BleScanMode.Passive);

        Assert.Equal(new DateTime(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc), adv.TimestampUtc);
        Assert.Equal(DateTimeKind.Utc, adv.TimestampUtc.Kind);
    }

    [Fact]
    public void Rssi127_MeansNotAvailable_MappedToNull()
    {
        var raw = new WinRawAdvertisement(1, 127, DateTimeOffset.UtcNow, WinAdvertisementKind.ConnectableUndirected, Array.Empty<AdSection>());
        Assert.Null(WinRtReportMapper.ToAdvertisement(raw, BleScanMode.Passive).Rssi);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, true)]
    [InlineData(5, false)]
    public void OnlyScanResponseKind_IsScanResponse(int kind, bool expected)
    {
        var raw = new WinRawAdvertisement(1, -50, DateTimeOffset.UtcNow, (WinAdvertisementKind)kind, Array.Empty<AdSection>());
        Assert.Equal(expected, WinRtReportMapper.ToAdvertisement(raw, BleScanMode.Active).IsScanResponse);
    }

    [Fact]
    public void NullRaw_Throws()
        => Assert.Throws<ArgumentNullException>(() => WinRtReportMapper.ToAdvertisement(null!, BleScanMode.Passive));
}
