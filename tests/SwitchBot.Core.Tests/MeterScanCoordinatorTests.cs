using SwitchBot.Ble;

namespace SwitchBot.Core.Tests;

public class MeterScanCoordinatorTests
{
    private static (MeterScanCoordinator C, FakeSource S, MeterRegistry R, ManualTimeProvider T) Create(
        bool supportsPassive = true, bool alwaysActive = false, ActiveScanSchedulerOptions? scan = null, TimeSpan? tick = null)
    {
        var time = new ManualTimeProvider();
        var src = new FakeSource(supportsPassive);
        var reg = new MeterRegistry(timeProvider: time);
        var c = new MeterScanCoordinator(src, reg, new MeterScanCoordinatorOptions
        {
            ActiveScan = scan ?? new ActiveScanSchedulerOptions(),
            AlwaysActive = alwaysActive,
            TickInterval = tick ?? Timeout.InfiniteTimeSpan,
        }, time);
        return (c, src, reg, time);
    }

    [Fact]
    public async Task Start_PassiveCapable_BeginsWithStartupActiveBurst_ThenPassive()
    {
        var (c, s, _, t) = Create(scan: new ActiveScanSchedulerOptions { IntervalSec = 3600, DurationSec = 30 });

        await c.StartAsync();
        Assert.Equal(new[] { BleScanMode.Active }, s.Starts);

        t.AdvanceSeconds(29);
        await c.TickAsync();
        Assert.Empty(s.ModeChanges);

        t.AdvanceSeconds(1);
        await c.TickAsync();
        Assert.Equal(new[] { BleScanMode.Passive }, s.ModeChanges);
        Assert.Equal(BleScanMode.Passive, c.RequestedMode);
    }

    [Fact]
    public async Task Periodic_Burst_EveryInterval()
    {
        var (c, s, _, t) = Create(scan: new ActiveScanSchedulerOptions { IntervalSec = 100, DurationSec = 10, MinGapSec = 0 });
        await c.StartAsync();
        t.AdvanceSeconds(10); await c.TickAsync();   // burst over
        t.AdvanceSeconds(90); await c.TickAsync();   // next periodic burst

        Assert.Equal(new[] { BleScanMode.Passive, BleScanMode.Active }, s.ModeChanges);
    }

    [Fact]
    public async Task AlwaysActive_NeverSwitchesToPassive()
    {
        var (c, s, _, t) = Create(alwaysActive: true);
        await c.StartAsync();
        t.AdvanceSeconds(4000);
        await c.TickAsync();

        Assert.Equal(new[] { BleScanMode.Active }, s.Starts);
        Assert.Empty(s.ModeChanges);
    }

    [Fact]
    public async Task NoPassiveSupport_StartsActive_NoModeChanges()
    {
        var (c, s, _, t) = Create(supportsPassive: false);
        await c.StartAsync();
        t.AdvanceSeconds(4000);
        await c.TickAsync();

        Assert.Equal(new[] { BleScanMode.Active }, s.Starts);
        Assert.Empty(s.ModeChanges);
    }

    [Fact]
    public async Task Advertisements_FlowIntoRegistry()
    {
        var (c, s, r, _) = Create();
        r.Register(TestPackets.W1);
        var received = new List<MeterReceivedEventArgs>();
        r.Received += (_, e) => received.Add(e);
        await c.StartAsync();

        s.Raise(TestPackets.Adv(TestPackets.W1, 12.6, 75));

        var e = Assert.Single(received);
        Assert.Equal(12.6, e.TemperatureC);
        Assert.Equal(75, e.Humidity);
    }

    [Fact]
    public async Task RegistryActiveScanRequest_TriggersBurstOnNextTick()
    {
        var (c, s, r, t) = Create(scan: new ActiveScanSchedulerOptions { IntervalSec = 0, DurationSec = 30, MinGapSec = 0, BurstOnStart = false });
        r.Register(TestPackets.W1);
        await c.StartAsync();
        Assert.Equal(new[] { BleScanMode.Passive }, s.Starts);

        s.Raise(TestPackets.Adv(TestPackets.W1, 12.6, 75)); // first reception → ActiveScanRequested
        t.AdvanceSeconds(1);
        await c.TickAsync();

        Assert.Equal(new[] { BleScanMode.Active }, s.ModeChanges);
    }

    [Fact]
    public async Task Tick_EvaluatesStaleness()
    {
        var (c, s, r, t) = Create(alwaysActive: true);
        r.Register(TestPackets.W1, staleTimeoutSec: 10);
        var alive = new List<bool>();
        r.AliveChanged += (_, e) => alive.Add(e.IsAlive);
        await c.StartAsync();
        s.Raise(TestPackets.Adv(TestPackets.W1, 12.6, 75));

        t.AdvanceSeconds(10);
        await c.TickAsync();

        Assert.Equal(new[] { true, false }, alive);
    }

    [Fact]
    public async Task Stop_StopsSource_MarksAllNotAlive_AndUnsubscribes()
    {
        var (c, s, r, _) = Create(alwaysActive: true);
        r.Register(TestPackets.W1);
        var alive = new List<bool>();
        var received = 0;
        r.AliveChanged += (_, e) => alive.Add(e.IsAlive);
        r.Received += (_, _) => received++;
        await c.StartAsync();
        s.Raise(TestPackets.Adv(TestPackets.W1, 12.6, 75));

        await c.StopAsync();
        s.Raise(TestPackets.Adv(TestPackets.W1, 12.6, 75));

        Assert.Equal(1, s.Stops);
        Assert.Equal(new[] { true, false }, alive);
        Assert.Equal(1, received);
        Assert.False(c.IsRunning);
    }

    [Fact]
    public async Task Start_Twice_Throws()
    {
        var (c, _, _, _) = Create();
        await c.StartAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => c.StartAsync());
    }

    [Fact]
    public async Task Stop_WhenNotStarted_IsNoOp()
    {
        var (c, s, _, _) = Create();
        await c.StopAsync();
        Assert.Equal(0, s.Stops);
    }

    [Fact]
    public async Task Loop_TicksPeriodically()
    {
        var (c, s, _, t) = Create(scan: new ActiveScanSchedulerOptions { IntervalSec = 3600, DurationSec = 30 }, tick: TimeSpan.FromMilliseconds(10));
        await using var _c = c;
        await c.StartAsync();

        t.AdvanceSeconds(31);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (s.ModeChanges.Count == 0 && sw.ElapsedMilliseconds < 5000) await Task.Delay(10);

        Assert.Equal(new[] { BleScanMode.Passive }, s.ModeChanges.ToArray());
    }

    [Fact]
    public async Task SourceStartFailure_LeavesCoordinatorStopped()
    {
        var (c, s, _, _) = Create();
        s.StartFailure = new InvalidOperationException("config");

        await Assert.ThrowsAsync<InvalidOperationException>(() => c.StartAsync());

        Assert.False(c.IsRunning);
    }

    [Fact]
    public void Constructor_ValidatesArguments()
    {
        var reg = new MeterRegistry();
        Assert.Throws<ArgumentNullException>(() => new MeterScanCoordinator(null!, reg));
        Assert.Throws<ArgumentNullException>(() => new MeterScanCoordinator(new FakeSource(true), null!));
    }

    internal sealed class FakeSource : IBleAdvertisementSource
    {
        public FakeSource(bool supportsPassive) => SupportsPassive = supportsPassive;

        public List<BleScanMode> Starts { get; } = new();
        public List<BleScanMode> ModeChanges { get; } = new();
        public int Stops { get; private set; }
        public Exception? StartFailure { get; set; }

        public string BackendName => "Fake";
        public bool SupportsPassive { get; }
        public BleScanMode CurrentMode { get; private set; }
        public BleAdapterState AdapterState { get; private set; }
        public bool IsRunning { get; private set; }

        public event EventHandler<BleAdvertisement>? AdvertisementReceived;
        public event EventHandler<BleAdapterStateChangedEventArgs>? AdapterStateChanged;

        public Task StartAsync(BleScanMode mode, CancellationToken cancellationToken = default)
        {
            if (StartFailure is not null) throw StartFailure;
            Starts.Add(mode);
            CurrentMode = SupportsPassive ? mode : BleScanMode.Active;
            IsRunning = true;
            AdapterState = BleAdapterState.Available;
            AdapterStateChanged?.Invoke(this, new BleAdapterStateChangedEventArgs(AdapterState, "ok", DateTime.UtcNow));
            return Task.CompletedTask;
        }

        public Task SetModeAsync(BleScanMode mode, CancellationToken cancellationToken = default)
        {
            if (!SupportsPassive) return Task.CompletedTask;
            lock (ModeChanges) ModeChanges.Add(mode);
            CurrentMode = mode;
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken = default)
        {
            Stops++;
            IsRunning = false;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        public void Raise(BleAdvertisement adv) => AdvertisementReceived?.Invoke(this, adv);
    }
}
