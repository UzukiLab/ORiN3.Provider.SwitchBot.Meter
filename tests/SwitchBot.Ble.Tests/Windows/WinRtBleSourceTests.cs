using System.Collections.Concurrent;
using SwitchBot.Ble.Windows;
using static SwitchBot.Ble.Tests.TestWait;

namespace SwitchBot.Ble.Tests.Windows;

public class WinRtBleSourceTests
{
    private static readonly TimeSpan T = TimeSpan.FromSeconds(5);

    private static (WinRtBleSource Source, FakeWinRuntime Runtime) Create(Action<string, bool>? log = null)
    {
        var rt = new FakeWinRuntime();
        var src = new WinRtBleSource(new BleSourceOptions { Log = log, RetryDelays = new[] { TimeSpan.FromMilliseconds(1) } }, rt);
        return (src, rt);
    }

    [Fact]
    public async Task Identity_WinRT_SupportsPassive()
    {
        var (src, _) = Create();
        await using var _s = src;
        Assert.Equal("WinRT", src.BackendName);
        Assert.True(src.SupportsPassive);
    }

    [Fact]
    public async Task Start_CreatesWatcherInRequestedMode_StartsIt_AndReportsAvailable()
    {
        var (src, rt) = Create();
        await using var _s = src;

        await src.StartAsync(BleScanMode.Passive).WaitAsync(T);

        var w = Assert.Single(rt.Watchers);
        Assert.Equal(BleScanMode.Passive, w.Mode);
        Assert.True(w.Started);
        Assert.Equal(BleAdapterState.Available, src.AdapterState);
    }

    [Fact]
    public async Task NoAdapter_ReportsUnavailableWithProbeReason_AndRetries()
    {
        var (src, rt) = Create();
        await using var _s = src;
        rt.Probes.Enqueue(new WinAdapterProbe(false, "No Bluetooth adapter found"));
        var states = new ConcurrentQueue<BleAdapterStateChangedEventArgs>();
        src.AdapterStateChanged += (_, e) => states.Enqueue(e);

        await src.StartAsync(BleScanMode.Passive).WaitAsync(T);
        await Eventually(() => src.AdapterState == BleAdapterState.Available);

        Assert.Equal("No Bluetooth adapter found", states.First().Reason);
        Assert.Equal(BleAdapterState.Unavailable, states.First().State);
        Assert.Single(rt.Watchers); // no watcher was created for the failed probe
    }

    [Fact]
    public async Task Received_IsMappedAndPublished_WithSessionMode()
    {
        var (src, rt) = Create();
        await using var _s = src;
        var got = new ConcurrentQueue<BleAdvertisement>();
        src.AdvertisementReceived += (_, a) => got.Enqueue(a);
        await src.StartAsync(BleScanMode.Active).WaitAsync(T);

        rt.Watchers.Single().RaiseReceived(new WinRawAdvertisement(0xC123456789AB, -60, DateTimeOffset.UtcNow,
            WinAdvertisementKind.ConnectableUndirected, AdvertisingDataParser.SplitSections(Hex.Bytes("0E FF 69 09 C1 23 45 67 89 AB 24 03 09 94 30"))));

        var adv = Assert.Single(got);
        Assert.Equal(BleScanMode.Active, adv.ScanMode);
        Assert.True(adv.ManufacturerData.ContainsKey(0x0969));
    }

    [Fact]
    public async Task WatcherStoppedWithError_ReportsUnavailable_AndRestartsNewWatcher()
    {
        var (src, rt) = Create();
        await using var _s = src;
        var states = new ConcurrentQueue<BleAdapterStateChangedEventArgs>();
        src.AdapterStateChanged += (_, e) => states.Enqueue(e);
        await src.StartAsync(BleScanMode.Passive).WaitAsync(T);
        var first = rt.Watchers.Single();

        first.RaiseStopped("RadioNotAvailable");
        await Eventually(() => rt.Watchers.Count == 2 && rt.Watchers.Last().Started);

        Assert.Contains(states, s => s.State == BleAdapterState.Unavailable && s.Reason.Contains("RadioNotAvailable"));
        Assert.True(first.Disposed);
        Assert.Equal(BleAdapterState.Available, src.AdapterState);
    }

    [Fact]
    public async Task WatcherStartThrows_ReportsUnavailable()
    {
        var (src, rt) = Create();
        await using var _s = src;
        rt.StartFailures.Enqueue(new UnauthorizedAccessException("denied"));
        var states = new ConcurrentQueue<BleAdapterStateChangedEventArgs>();
        src.AdapterStateChanged += (_, e) => states.Enqueue(e);

        await src.StartAsync(BleScanMode.Passive).WaitAsync(T);

        Assert.Contains("denied", states.First().Reason);
        Assert.Equal(BleAdapterState.Unavailable, states.First().State);
    }

    [Fact]
    public async Task WatcherAbortedAfterStart_ReportsUnavailable()
    {
        var (src, rt) = Create();
        await using var _s = src;
        rt.AbortOnStart.Enqueue(true);
        var states = new ConcurrentQueue<BleAdapterStateChangedEventArgs>();
        src.AdapterStateChanged += (_, e) => states.Enqueue(e);

        await src.StartAsync(BleScanMode.Passive).WaitAsync(T);

        Assert.Contains("Aborted", states.First().Reason);
    }

    [Fact]
    public async Task SetModeActive_StopsOldWatcher_StartsActiveWatcher()
    {
        var (src, rt) = Create();
        await using var _s = src;
        await src.StartAsync(BleScanMode.Passive).WaitAsync(T);

        await src.SetModeAsync(BleScanMode.Active);
        await Eventually(() => rt.Watchers.Count == 2 && rt.Watchers.Last().Started);

        Assert.True(rt.Watchers.First().StopCalled);
        Assert.True(rt.Watchers.First().Disposed);
        Assert.Equal(BleScanMode.Active, rt.Watchers.Last().Mode);
    }

    [Fact]
    public async Task Stop_StopsAndDisposesWatcher()
    {
        var (src, rt) = Create();
        await using var _s = src;
        await src.StartAsync(BleScanMode.Passive).WaitAsync(T);

        await src.StopAsync().WaitAsync(T);

        var w = rt.Watchers.Single();
        Assert.True(w.StopCalled);
        Assert.True(w.Disposed);
        Assert.False(src.IsRunning);
    }

    [Fact]
    public async Task ReceivedAfterSessionEnded_IsNotPublished()
    {
        var (src, rt) = Create();
        await using var _s = src;
        var got = new ConcurrentQueue<BleAdvertisement>();
        src.AdvertisementReceived += (_, a) => got.Enqueue(a);
        await src.StartAsync(BleScanMode.Passive).WaitAsync(T);
        await src.StopAsync().WaitAsync(T);

        rt.Watchers.Single().RaiseReceived(new WinRawAdvertisement(1, -50, DateTimeOffset.UtcNow, WinAdvertisementKind.ConnectableUndirected, Array.Empty<AdSection>()));

        Assert.Empty(got);
    }

    [Fact]
    public void Factory_CreatesWinRtSource_WithoutTouchingWinRt()
    {
        // Runs on Linux too: constructing the source must not load any WinRT type.
        IBleAdvertisementSourceFactory f = new BleSourceFactory();
        var src = f.Create(new BleSourceOptions());
        Assert.IsType<WinRtBleSource>(src);
        Assert.Equal(BleAdapterState.Unknown, src.AdapterState);
    }
}

internal sealed class FakeWinRuntime : IWinBleRuntime
{
    public ConcurrentQueue<WinAdapterProbe> Probes { get; } = new();
    public ConcurrentQueue<Exception> StartFailures { get; } = new();
    public ConcurrentQueue<bool> AbortOnStart { get; } = new();
    private readonly List<FakeWatcher> _watchers = new();

    public IReadOnlyList<FakeWatcher> Watchers { get { lock (_watchers) return _watchers.ToArray(); } }

    public Task<WinAdapterProbe> ProbeAdapterAsync(CancellationToken cancellationToken)
        => Task.FromResult(Probes.TryDequeue(out var p) ? p : new WinAdapterProbe(true, "OK"));

    public IAdvertisementWatcher CreateWatcher(BleScanMode mode)
    {
        var w = new FakeWatcher(mode,
            StartFailures.TryDequeue(out var ex) ? ex : null,
            AbortOnStart.TryDequeue(out var a) && a);
        lock (_watchers) _watchers.Add(w);
        return w;
    }
}

internal sealed class FakeWatcher : IAdvertisementWatcher
{
    private readonly Exception? _startFailure;
    private readonly bool _abort;

    public FakeWatcher(BleScanMode mode, Exception? startFailure, bool abort)
    {
        Mode = mode;
        _startFailure = startFailure;
        _abort = abort;
    }

    public BleScanMode Mode { get; }
    public bool Started { get; private set; }
    public bool StopCalled { get; private set; }
    public bool Disposed { get; private set; }
    public string Status => _abort ? "Aborted" : Started ? "Started" : "Created";
    public bool IsAborted => _abort;

    public event Action<WinRawAdvertisement>? Received;
    public event Action<string>? Stopped;

    public void Start()
    {
        if (_startFailure is not null) throw _startFailure;
        Started = true;
    }

    public void Stop()
    {
        StopCalled = true;
        Stopped?.Invoke("Success");
    }

    public void Dispose() => Disposed = true;

    public void RaiseReceived(WinRawAdvertisement raw) => Received?.Invoke(raw);
    public void RaiseStopped(string error) => Stopped?.Invoke(error);
}
