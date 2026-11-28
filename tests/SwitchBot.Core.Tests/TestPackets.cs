using SwitchBot.Ble;

namespace SwitchBot.Core.Tests;

/// <summary>Builds BleAdvertisement reports like the backends deliver them.</summary>
internal static class TestPackets
{
    public static readonly MacAddress T1 = MacAddress.Parse("C1:23:45:67:89:AB");   // real 'T'
    public static readonly MacAddress W1 = MacAddress.Parse("E4:56:78:9A:BC:DE");   // real 'w'
    public static readonly MacAddress X1 = MacAddress.Parse("C0:FF:EE:00:00:01");   // synthetic

    /// <summary>Encodes a meter manufacturer payload (inverse of the parser). Bytes 6/7 as in the real 'T' capture.</summary>
    public static byte[] MfgPayload(MacAddress mac, double tempC, int humidity, int length = 11, bool fahrenheitFlag = false)
    {
        var p = new byte[length];
        for (int i = 0; i < 6; i++) p[i] = (byte)(mac.Value >> (8 * (5 - i)));
        p[6] = 0x24; p[7] = 0x03;
        int tenths = (int)Math.Round(Math.Abs(tempC) * 10);
        p[8] = (byte)(tenths % 10);
        p[9] = (byte)((tempC >= 0 ? 0x80 : 0) | (tenths / 10));
        p[10] = (byte)((fahrenheitFlag ? 0x80 : 0) | humidity);
        return p;
    }

    public static BleAdvertisement Adv(MacAddress mac, double tempC, int humidity, short? rssi = -60, int length = 11,
        BleScanMode mode = BleScanMode.Passive, MacAddress? embedded = null)
        => new()
        {
            TimestampUtc = DateTime.UtcNow,
            Address = mac.Value,
            Rssi = rssi,
            ScanMode = mode,
            ManufacturerData = new Dictionary<ushort, byte[]> { [0x0969] = MfgPayload(embedded ?? mac, tempC, humidity, length) },
        };

    public static BleAdvertisement RawMfg(MacAddress mac, byte[] payload, short rssi = -60, ushort company = 0x0969)
        => new()
        {
            TimestampUtc = DateTime.UtcNow,
            Address = mac.Value,
            Rssi = rssi,
            ManufacturerData = new Dictionary<ushort, byte[]> { [company] = payload },
        };

    public static BleAdvertisement ScanResponse(MacAddress mac, string serviceDataHex, short rssi = -70)
        => new()
        {
            TimestampUtc = DateTime.UtcNow,
            Address = mac.Value,
            Rssi = rssi,
            IsScanResponse = true,
            ScanMode = BleScanMode.Active,
            ServiceData = new Dictionary<Guid, byte[]> { [MeterAdvertisementParser.ServiceUuid] = Hex.Bytes(serviceDataHex) },
        };

    /// <summary>BlueZ style: manufacturer data and service data in one report.</summary>
    public static BleAdvertisement Combined(MacAddress mac, double tempC, int humidity, string serviceDataHex, short rssi = -60)
        => new()
        {
            TimestampUtc = DateTime.UtcNow,
            Address = mac.Value,
            Rssi = rssi,
            ScanMode = BleScanMode.Active,
            ManufacturerData = new Dictionary<ushort, byte[]> { [0x0969] = MfgPayload(mac, tempC, humidity) },
            ServiceData = new Dictionary<Guid, byte[]> { [MeterAdvertisementParser.ServiceUuid] = Hex.Bytes(serviceDataHex) },
        };
}

/// <summary>Registry + fake clock + recorded events.</summary>
internal sealed class RegistryFixture
{
    public ManualTimeProvider Clock { get; } = new();
    public MeterRegistry Registry { get; }
    public List<MeterReceivedEventArgs> Received { get; } = new();
    public List<MeterAliveChangedEventArgs> AliveChanged { get; } = new();
    public List<ActiveScanRequestEventArgs> ScanRequests { get; } = new();
    public List<DiscoveryChangedEventArgs> Discovery { get; } = new();
    public List<MeterAdvertisementObservedEventArgs> Observed { get; } = new();

    public RegistryFixture(MeterRegistryOptions? options = null)
    {
        Registry = new MeterRegistry(options, Clock);
        Registry.Received += (_, e) => Received.Add(e);
        Registry.AliveChanged += (_, e) => AliveChanged.Add(e);
        Registry.ActiveScanRequested += (_, e) => ScanRequests.Add(e);
        Registry.DiscoveryChanged += (_, e) => Discovery.Add(e);
        Registry.AdvertisementObserved += (_, e) => Observed.Add(e);
    }

    public DateTime Now => Clock.GetUtcNow().UtcDateTime;
}
