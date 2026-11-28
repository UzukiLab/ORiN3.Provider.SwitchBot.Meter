using static SwitchBot.Ble.Tests.TestWait;
using System.Collections.Concurrent;

namespace SwitchBot.Ble.Tests.Abstractions;

public class SupervisedBleSourceTests
{
    [Fact]
    public async Task Start_SessionReportsScanning_StateAvailable_AndStartReturns()
    {
        await using var src = new ScriptedSource(supportsPassive: true);
        src.Script.Enqueue(Session.RunUntilCancelled());
        var states = Capture(src);

        await src.StartAsync(BleScanMode.Passive).WaitAsync(Timeout);

        Assert.True(src.IsRunning);
        Assert.Equal(BleAdapterState.Available, src.AdapterState);
        Assert.Equal(BleScanMode.Passive, src.CurrentMode);
        Assert.Equal(new[] { BleAdapterState.Available }, states.Select(s => s.State));
        Assert.Equal(BleScanMode.Passive, src.Modes.Single());
    }

    [Fact]
    public async Task Start_AdapterUnavailable_DoesNotThrow_ReportsUnavailableWithReason_ThenRetries()
    {
        await using var src = new ScriptedSource(supportsPassive: true);
        src.Script.Enqueue(Session.Fail(new BleAdapterUnavailableException("Radio is off")));
        src.Script.Enqueue(Session.RunUntilCancelled());
        var states = Capture(src);

        await src.StartAsync(BleScanMode.Passive).WaitAsync(Timeout);
        Assert.Equal(BleAdapterState.Unavailable, states.First().State);
        Assert.Equal("Radio is off", states.First().Reason);

        await Eventually(() => src.AdapterState == BleAdapterState.Available);
        Assert.Equal(new[] { BleAdapterState.Unavailable, BleAdapterState.Available }, states.Select(s => s.State));
        Assert.Equal(new[] { TimeSpan.FromSeconds(1) }, src.Delays);
    }

    [Fact]
    public async Task Retry_UsesBackoffSequence_AndResetsAfterSuccess()
    {
        await using var src = new ScriptedSource(supportsPassive: true);
        src.Script.Enqueue(Session.Fail(new BleAdapterUnavailableException("a")));
        src.Script.Enqueue(Session.Fail(new BleAdapterUnavailableException("b")));
        src.Script.Enqueue(Session.Fail(new BleAdapterUnavailableException("c")));
        src.Script.Enqueue(Session.ScanThenFail(new BleAdapterUnavailableException("d")));
        src.Script.Enqueue(Session.Fail(new BleAdapterUnavailableException("e")));
        src.Script.Enqueue(Session.RunUntilCancelled());

        await src.StartAsync(BleScanMode.Passive).WaitAsync(Timeout);
        await Eventually(() => src.Script.IsEmpty && src.AdapterState == BleAdapterState.Available);

        Assert.Equal(new[] { 1, 2, 5, 1, 2 }.Select(s => TimeSpan.FromSeconds(s)), src.Delays);
    }

    [Fact]
    public async Task UnexpectedException_IsTreatedAsUnavailable_WithTypeInReason_AndLogged()
    {
        var log = new ConcurrentQueue<(string Msg, bool Err)>();
        await using var src = new ScriptedSource(supportsPassive: true, log: (m, e) => log.Enqueue((m, e)));
        src.Script.Enqueue(Session.Fail(new InvalidOperationException("boom")));
        src.Script.Enqueue(Session.RunUntilCancelled());
        var states = Capture(src);

        await src.StartAsync(BleScanMode.Passive).WaitAsync(Timeout);

        Assert.Contains("InvalidOperationException", states.First().Reason);
        Assert.Contains("boom", states.First().Reason);
        Assert.Contains(log, l => l.Err && l.Msg.Contains("boom"));
    }

    [Fact]
    public async Task SessionEndingWithoutError_IsUnexpectedStop_AndRetried()
    {
        await using var src = new ScriptedSource(supportsPassive: true);
        src.Script.Enqueue(Session.ScanThenReturn());
        src.Script.Enqueue(Session.RunUntilCancelled());
        var states = Capture(src);

        await src.StartAsync(BleScanMode.Passive).WaitAsync(Timeout);
        await Eventually(() => states.Count >= 3);

        Assert.Equal(new[] { BleAdapterState.Available, BleAdapterState.Unavailable, BleAdapterState.Available }, states.Select(s => s.State).Take(3));
        Assert.Contains("unexpectedly", states.ElementAt(1).Reason);
    }

    [Fact]
    public async Task SetMode_RestartsSessionInNewMode_WithoutUnavailableOrDelay()
    {
        await using var src = new ScriptedSource(supportsPassive: true);
        src.Script.Enqueue(Session.RunUntilCancelled());
        src.Script.Enqueue(Session.RunUntilCancelled());
        var states = Capture(src);
        await src.StartAsync(BleScanMode.Passive).WaitAsync(Timeout);

        await src.SetModeAsync(BleScanMode.Active).WaitAsync(Timeout);
        await Eventually(() => src.Modes.Count == 2);

        Assert.Equal(new[] { BleScanMode.Passive, BleScanMode.Active }, src.Modes);
        Assert.Equal(BleScanMode.Active, src.CurrentMode);
        Assert.Equal(new[] { BleAdapterState.Available }, states.Select(s => s.State));
        Assert.Empty(src.Delays);
    }

    [Fact]
    public async Task SetMode_SameMode_DoesNotRestart()
    {
        await using var src = new ScriptedSource(supportsPassive: true);
        src.Script.Enqueue(Session.RunUntilCancelled());
        await src.StartAsync(BleScanMode.Active).WaitAsync(Timeout);

        await src.SetModeAsync(BleScanMode.Active);
        await Task.Delay(50);

        Assert.Single(src.Modes);
    }

    [Fact]
    public async Task SetMode_BeforeStart_OnlyChangesInitialModeLater()
    {
        await using var src = new ScriptedSource(supportsPassive: true);
        src.Script.Enqueue(Session.RunUntilCancelled());

        await src.SetModeAsync(BleScanMode.Active);
        Assert.False(src.IsRunning);
        await src.StartAsync(BleScanMode.Passive).WaitAsync(Timeout);

        Assert.Equal(BleScanMode.Passive, src.Modes.Single());
    }

    [Fact]
    public async Task NoPassiveSupport_AlwaysActive_AndSetModeIgnored()
    {
        await using var src = new ScriptedSource(supportsPassive: false);
        src.Script.Enqueue(Session.RunUntilCancelled());

        await src.StartAsync(BleScanMode.Passive).WaitAsync(Timeout);
        await src.SetModeAsync(BleScanMode.Passive);
        await Task.Delay(50);

        Assert.Equal(BleScanMode.Active, src.CurrentMode);
        Assert.Equal(BleScanMode.Active, src.Modes.Single());
    }

    [Fact]
    public async Task Stop_CancelsSession_NoUnavailableEvent_NotRunning()
    {
        await using var src = new ScriptedSource(supportsPassive: true);
        src.Script.Enqueue(Session.RunUntilCancelled());
        var states = Capture(src);
        await src.StartAsync(BleScanMode.Passive).WaitAsync(Timeout);

        await src.StopAsync().WaitAsync(Timeout);

        Assert.False(src.IsRunning);
        Assert.Equal(1, src.SessionsCancelled);
        Assert.Equal(new[] { BleAdapterState.Available }, states.Select(s => s.State));
    }

    [Fact]
    public async Task Stop_DuringRetryDelay_EndsLoop()
    {
        await using var src = new ScriptedSource(supportsPassive: true) { BlockDelays = true };
        src.Script.Enqueue(Session.Fail(new BleAdapterUnavailableException("off")));
        await src.StartAsync(BleScanMode.Passive).WaitAsync(Timeout);
        await Eventually(() => src.Delays.Count == 1);

        await src.StopAsync().WaitAsync(Timeout);

        Assert.False(src.IsRunning);
        Assert.Single(src.Modes);
    }

    [Fact]
    public async Task Stop_WhenNotRunning_IsNoOp()
    {
        await using var src = new ScriptedSource(supportsPassive: true);
        await src.StopAsync();
        Assert.False(src.IsRunning);
    }

    [Fact]
    public async Task Start_Twice_Throws()
    {
        await using var src = new ScriptedSource(supportsPassive: true);
        src.Script.Enqueue(Session.RunUntilCancelled());
        await src.StartAsync(BleScanMode.Passive).WaitAsync(Timeout);

        await Assert.ThrowsAsync<InvalidOperationException>(() => src.StartAsync(BleScanMode.Passive));
    }

    [Fact]
    public async Task Restart_AfterStop_Works()
    {
        await using var src = new ScriptedSource(supportsPassive: true);
        src.Script.Enqueue(Session.RunUntilCancelled());
        src.Script.Enqueue(Session.RunUntilCancelled());
        await src.StartAsync(BleScanMode.Passive).WaitAsync(Timeout);
        await src.StopAsync().WaitAsync(Timeout);

        await src.StartAsync(BleScanMode.Active).WaitAsync(Timeout);

        Assert.True(src.IsRunning);
        Assert.Equal(new[] { BleScanMode.Passive, BleScanMode.Active }, src.Modes);
    }

    [Fact]
    public async Task Published_Advertisements_AreRaised_HandlerExceptionsDoNotStopScanning()
    {
        var log = new ConcurrentQueue<(string Msg, bool Err)>();
        await using var src = new ScriptedSource(supportsPassive: true, log: (m, e) => log.Enqueue((m, e)));
        var adv1 = new BleAdvertisement { Address = 1, TimestampUtc = DateTime.UtcNow };
        var adv2 = new BleAdvertisement { Address = 2, TimestampUtc = DateTime.UtcNow };
        src.Script.Enqueue(Session.PublishThenRun(adv1, adv2));
        var received = new ConcurrentQueue<BleAdvertisement>();
        src.AdvertisementReceived += (_, a) => { received.Enqueue(a); if (a.Address == 1) throw new Exception("handler bug"); };

        await src.StartAsync(BleScanMode.Passive).WaitAsync(Timeout);
        await Eventually(() => received.Count == 2);

        Assert.Equal(new ulong[] { 1, 2 }, received.Select(a => a.Address));
        Assert.True(src.IsRunning);
        Assert.Contains(log, l => l.Err && l.Msg.Contains("handler bug"));
    }

    [Fact]
    public async Task StateHandlerException_IsSwallowed()
    {
        await using var src = new ScriptedSource(supportsPassive: true);
        src.Script.Enqueue(Session.RunUntilCancelled());
        src.AdapterStateChanged += (_, _) => throw new Exception("bad handler");

        await src.StartAsync(BleScanMode.Passive).WaitAsync(Timeout);

        Assert.Equal(BleAdapterState.Available, src.AdapterState);
    }

    [Fact]
    public async Task StateChange_TimestampIsUtc()
    {
        await using var src = new ScriptedSource(supportsPassive: true);
        src.Script.Enqueue(Session.RunUntilCancelled());
        var states = Capture(src);

        await src.StartAsync(BleScanMode.Passive).WaitAsync(Timeout);

        Assert.Equal(DateTimeKind.Utc, states.Single().TimestampUtc.Kind);
    }

    [Fact]
    public void Constructor_NullOptions_UsesDefaults()
    {
        var src = new ScriptedSource(supportsPassive: true, options: null);
        Assert.Equal(BleAdapterState.Unknown, src.AdapterState);
        Assert.False(src.IsRunning);
    }

    // ---- helpers ----

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private static ConcurrentQueue<BleAdapterStateChangedEventArgs> Capture(IBleAdvertisementSource src)
    {
        var q = new ConcurrentQueue<BleAdapterStateChangedEventArgs>();
        src.AdapterStateChanged += (_, e) => q.Enqueue(e);
        return q;
    }

    private sealed class ScriptedSource : SupervisedBleSource
    {
        private readonly bool _supportsPassive;

        public ScriptedSource(bool supportsPassive, Action<string, bool>? log = null, BleSourceOptions? options = null)
            : base(options ?? new BleSourceOptions { Log = log })
        {
            _supportsPassive = supportsPassive;
            DelayAsync = async (d, ct) =>
            {
                Delays.Enqueue(d);
                if (BlockDelays) await Task.Delay(System.Threading.Timeout.Infinite, ct);
            };
        }

        public ConcurrentQueue<SessionScript> Script { get; } = new();
        public ConcurrentQueue<TimeSpan> Delays { get; } = new();
        public List<BleScanMode> Modes { get; } = new();
        public int SessionsCancelled;
        public bool BlockDelays { get; set; }

        public override string BackendName => "Scripted";
        public override bool SupportsPassive => _supportsPassive;

        protected override async Task RunSessionAsync(BleScanMode mode, IBleSessionSink sink, CancellationToken cancellationToken)
        {
            lock (Modes) Modes.Add(mode);
            if (!Script.TryDequeue(out var session)) session = (_, ct) => Task.Delay(System.Threading.Timeout.Infinite, ct);
            try { await session(sink, cancellationToken); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                Interlocked.Increment(ref SessionsCancelled);
                throw;
            }
        }
    }
}

internal static class Session
{
    public static SessionScript RunUntilCancelled() => async (sink, ct) =>
    {
        sink.ReportScanning();
        await Task.Delay(Timeout.Infinite, ct);
    };

    public static SessionScript Fail(Exception ex) => (_, _) => Task.FromException(ex);

    public static SessionScript ScanThenFail(Exception ex) => (sink, _) =>
    {
        sink.ReportScanning();
        return Task.FromException(ex);
    };

    public static SessionScript ScanThenReturn() => (sink, _) =>
    {
        sink.ReportScanning();
        return Task.CompletedTask;
    };

    public static SessionScript PublishThenRun(params BleAdvertisement[] advs) => async (sink, ct) =>
    {
        sink.ReportScanning();
        foreach (var a in advs) sink.Publish(a);
        await Task.Delay(Timeout.Infinite, ct);
    };
}

internal delegate Task SessionScript(IBleSessionSink sink, CancellationToken ct);
