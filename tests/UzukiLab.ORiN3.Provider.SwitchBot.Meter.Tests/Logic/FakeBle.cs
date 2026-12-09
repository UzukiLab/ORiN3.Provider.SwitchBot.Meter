using SwitchBot.Ble;
using SwitchBot.Core;
using SwitchBot.Meter.ProviderLogic;

namespace UzukiLab.ORiN3.Provider.SwitchBot.Meter.Tests.Logic;

/// <summary>In-memory BLE backend. Tests push advertisements with <see cref="Emit"/>.</summary>
public sealed class FakeSource : IBleAdvertisementSource
{
    private readonly object _gate = new();

    public FakeSource(BleSourceOptions options) { Options = options; }

    public BleSourceOptions Options { get; }
    public string BackendName => "Fake";
    public bool SupportsPassive { get; set; } = true;
    public BleScanMode CurrentMode { get; private set; }
    public BleAdapterState AdapterState { get; private set; }
    public bool IsRunning { get; private set; }
    public bool Disposed { get; private set; }
    public int StartCount { get; private set; }
    public int StopCount { get; private set; }
    public List<BleScanMode> ModeChanges { get; } = new();

    /// <summary>State reported by StartAsync (Available by default).</summary>
    public BleAdapterState StateOnStart { get; set; } = BleAdapterState.Available;
    public string ReasonOnStart { get; set; } = "Powered=false";
    public Exception? StartException { get; set; }

    public event EventHandler<BleAdvertisement>? AdvertisementReceived;
    public event EventHandler<BleAdapterStateChangedEventArgs>? AdapterStateChanged;

    public Task StartAsync(BleScanMode mode, CancellationToken cancellationToken = default)
    {
        StartCount++;
        if (StartException is not null) throw StartException;
        lock (_gate) { IsRunning = true; CurrentMode = SupportsPassive ? mode : BleScanMode.Active; }
        SetAdapterState(StateOnStart, StateOnStart == BleAdapterState.Available ? "scanning" : ReasonOnStart);
        return Task.CompletedTask;
    }

    public Task SetModeAsync(BleScanMode mode, CancellationToken cancellationToken = default)
    {
        if (SupportsPassive) { CurrentMode = mode; ModeChanges.Add(mode); }
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        StopCount++;
        lock (_gate) IsRunning = false;
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        IsRunning = false;
        return ValueTask.CompletedTask;
    }

    public void SetAdapterState(BleAdapterState state, string reason)
    {
        AdapterState = state;
        AdapterStateChanged?.Invoke(this, new BleAdapterStateChangedEventArgs(state, reason, DateTime.UtcNow));
    }

    public void Emit(BleAdvertisement adv) => AdvertisementReceived?.Invoke(this, adv);
}

public sealed class FakeSourceProvider : IBleSourceProvider
{
    public List<FakeSource> Created { get; } = new();
    public Func<BleSourceOptions, FakeSource>? Factory { get; set; }
    public Exception? CreateException { get; set; }
    public FakeSource Last => Created[^1];

    public IBleAdvertisementSource Create(BleSourceOptions options)
    {
        if (CreateException is not null) throw CreateException;
        var s = Factory?.Invoke(options) ?? new FakeSource(options);
        Created.Add(s);
        return s;
    }
}

/// <summary>Advertisement builders (same encoding as SwitchBot.Core.Tests.TestPackets; real 'T' / 'w' layouts).</summary>
internal static class Adv
{
    public static readonly MacAddress T1 = MacAddress.Parse("C1:23:45:67:89:AB");
    public static readonly MacAddress W1 = MacAddress.Parse("E4:56:78:9A:BC:DE");
    public static readonly Guid ServiceUuid = MeterAdvertisementParser.ServiceUuid;

    public static byte[] MfgPayload(MacAddress mac, double tempC, int humidity, int length = 11)
    {
        var p = new byte[length];
        for (int i = 0; i < 6; i++) p[i] = (byte)(mac.Value >> (8 * (5 - i)));
        p[6] = 0x24; p[7] = 0x03;
        int tenths = (int)Math.Round(Math.Abs(tempC) * 10);
        p[8] = (byte)(tenths % 10);
        p[9] = (byte)((tempC >= 0 ? 0x80 : 0) | (tenths / 10));
        p[10] = (byte)humidity;
        return p;
    }

    public static BleAdvertisement Measurement(MacAddress mac, double tempC, int humidity, short? rssi = -60, int length = 11)
        => new()
        {
            TimestampUtc = DateTime.UtcNow,
            Address = mac.Value,
            Rssi = rssi,
            ManufacturerData = new Dictionary<ushort, byte[]> { [0x0969] = MfgPayload(mac, tempC, humidity, length) },
        };

    /// <summary>Scan response with service data: model byte, flags, battery.</summary>
    public static BleAdvertisement ScanResponse(MacAddress mac, char model, int battery, short rssi = -70)
        => new()
        {
            TimestampUtc = DateTime.UtcNow,
            Address = mac.Value,
            Rssi = rssi,
            IsScanResponse = true,
            ScanMode = BleScanMode.Active,
            ServiceData = new Dictionary<Guid, byte[]> { [ServiceUuid] = new[] { (byte)model, (byte)0x80, (byte)battery } },
        };
}
