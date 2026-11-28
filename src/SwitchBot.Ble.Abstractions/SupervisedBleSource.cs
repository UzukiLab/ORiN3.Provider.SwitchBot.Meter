namespace SwitchBot.Ble;

/// <summary>Thrown by a backend session when the adapter cannot be used right now (absent, powered off,
/// radio off, bluetoothd not running, no permission). The supervisor reports
/// <see cref="BleAdapterState.Unavailable"/> with <see cref="Exception.Message"/> as the reason and retries.</summary>
public sealed class BleAdapterUnavailableException : Exception
{
    public BleAdapterUnavailableException(string reason, Exception? inner = null) : base(reason, inner) { }
}

/// <summary>Callbacks a backend session uses to talk to its supervisor.</summary>
public interface IBleSessionSink
{
    /// <summary>Scanning is running: state becomes Available and the retry back-off is reset.</summary>
    void ReportScanning();

    /// <summary>Delivers one normalised report to <see cref="IBleAdvertisementSource.AdvertisementReceived"/>.</summary>
    void Publish(BleAdvertisement advertisement);
}

/// <summary>
/// Common supervisor for OS backends (review D5). A backend implements one "session" — open the adapter,
/// start scanning in the given mode, call <see cref="IBleSessionSink.ReportScanning"/>, publish reports,
/// and return/throw only when scanning ended. This class owns everything else:
/// <list type="bullet">
/// <item>session ended by an exception or unexpectedly → <see cref="BleAdapterState.Unavailable"/> + retry with <see cref="RetryBackoff"/>;</item>
/// <item><see cref="SetModeAsync"/> → the session is cancelled and restarted in the new mode (no Unavailable, no delay);</item>
/// <item><see cref="StopAsync"/> → the session is cancelled; no state event is raised.</item>
/// </list>
/// Events are raised on the backend's threads; handler exceptions are logged and swallowed.
/// </summary>
public abstract class SupervisedBleSource : IBleAdvertisementSource
{
    private readonly object _gate = new();
    private readonly BleSourceOptions _options;
    private readonly TimeProvider _time;
    private BleScanMode _mode = BleScanMode.Passive;
    private BleAdapterState _state = BleAdapterState.Unknown;
    private CancellationTokenSource? _stopCts;
    private CancellationTokenSource? _sessionCts;
    private Task? _loop;
    private TaskCompletionSource? _firstState;

    protected SupervisedBleSource(BleSourceOptions? options, TimeProvider? timeProvider = null)
    {
        _options = options ?? new BleSourceOptions();
        _time = timeProvider ?? TimeProvider.System;
        DelayAsync = (delay, ct) => Task.Delay(delay, _time, ct);
    }

    public abstract string BackendName { get; }

    public abstract bool SupportsPassive { get; }

    public BleScanMode CurrentMode
    {
        get { lock (_gate) return SupportsPassive ? _mode : BleScanMode.Active; }
    }

    public BleAdapterState AdapterState
    {
        get { lock (_gate) return _state; }
    }

    public bool IsRunning
    {
        get { lock (_gate) return _loop is not null; }
    }

    public event EventHandler<BleAdvertisement>? AdvertisementReceived;

    public event EventHandler<BleAdapterStateChangedEventArgs>? AdapterStateChanged;

    protected BleSourceOptions Options => _options;

    protected TimeProvider Time => _time;

    /// <summary>Retry wait; replaceable by tests.</summary>
    internal Func<TimeSpan, CancellationToken, Task> DelayAsync { get; set; }

    /// <summary>Runs one scanning session; see the class remarks.</summary>
    protected abstract Task RunSessionAsync(BleScanMode mode, IBleSessionSink sink, CancellationToken cancellationToken);

    public async Task StartAsync(BleScanMode mode, CancellationToken cancellationToken = default)
    {
        Task first;
        lock (_gate)
        {
            if (_loop is not null) throw new InvalidOperationException($"{BackendName}: scanning is already started.");
            _mode = mode;
            _stopCts = new CancellationTokenSource();
            _firstState = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            first = _firstState.Task;
            var stop = _stopCts.Token;
            _loop = Task.Run(() => RunLoopAsync(stop));
        }
        Log($"{BackendName}: start ({CurrentMode})", false);
        await first.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task SetModeAsync(BleScanMode mode, CancellationToken cancellationToken = default)
    {
        if (!SupportsPassive) return Task.CompletedTask;
        CancellationTokenSource? toCancel = null;
        lock (_gate)
        {
            if (_mode == mode) return Task.CompletedTask;
            _mode = mode;
            if (_loop is not null) toCancel = _sessionCts;
        }
        if (toCancel is not null)
        {
            Log($"{BackendName}: switching to {mode}", false);
            TryCancel(toCancel);
        }
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        Task? loop;
        CancellationTokenSource? stop;
        lock (_gate)
        {
            loop = _loop;
            stop = _stopCts;
        }
        if (loop is null || stop is null) return;
        TryCancel(stop);
        try { await loop.WaitAsync(cancellationToken).ConfigureAwait(false); }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(_loop, loop))
                {
                    _loop = null;
                    _stopCts = null;
                    _sessionCts = null;
                }
            }
            stop.Dispose();
            Log($"{BackendName}: stopped", false);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        await DisposeCoreAsync().ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }

    /// <summary>Releases backend resources after the loop has ended.</summary>
    protected virtual ValueTask DisposeCoreAsync() => ValueTask.CompletedTask;

    protected void Log(string message, bool isError)
    {
        try { _options.Log?.Invoke(message, isError); }
        catch { /* a logger must never break scanning */ }
    }

    private async Task RunLoopAsync(CancellationToken stop)
    {
        var backoff = new RetryBackoff(_options.RetryDelays);
        var sink = new Sink(this, backoff);
        while (!stop.IsCancellationRequested)
        {
            using var sessionCts = CancellationTokenSource.CreateLinkedTokenSource(stop);
            BleScanMode mode;
            lock (_gate)
            {
                _sessionCts = sessionCts;
                mode = SupportsPassive ? _mode : BleScanMode.Active;
            }

            string reason;
            try
            {
                await RunSessionAsync(mode, sink, sessionCts.Token).ConfigureAwait(false);
                if (sessionCts.IsCancellationRequested)
                {
                    if (stop.IsCancellationRequested) break;
                    continue;
                }
                reason = "Scanning stopped unexpectedly.";
            }
            catch (Exception) when (sessionCts.IsCancellationRequested)
            {
                // Stop or mode switch: errors raised while tearing down are expected.
                if (stop.IsCancellationRequested) break;
                continue;
            }
            catch (BleAdapterUnavailableException ex)
            {
                reason = ex.Message;
            }
            catch (Exception ex)
            {
                reason = $"{ex.GetType().Name}: {ex.Message}";
                Log($"{BackendName}: session failed: {ex}", true);
            }

            SetState(BleAdapterState.Unavailable, reason);
            var delay = backoff.NextDelay();
            Log($"{BackendName}: unavailable ({reason}); retry in {delay.TotalSeconds:0.#} s", true);
            try { await DelayAsync(delay, stop).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
        }
    }

    private void SetState(BleAdapterState state, string reason)
    {
        bool changed;
        TaskCompletionSource? first;
        lock (_gate)
        {
            changed = _state != state;
            _state = state;
            first = _firstState;
            _firstState = null;
        }
        if (changed)
        {
            var args = new BleAdapterStateChangedEventArgs(state, reason, _time.GetUtcNow().UtcDateTime);
            Invoke(AdapterStateChanged, args);
        }
        first?.TrySetResult();
    }

    private void Invoke<T>(EventHandler<T>? handler, T args)
    {
        if (handler is null) return;
        foreach (var d in handler.GetInvocationList())
        {
            try { ((EventHandler<T>)d)(this, args); }
            catch (Exception ex) { Log($"{BackendName}: event handler threw: {ex}", true); }
        }
    }

    private static void TryCancel(CancellationTokenSource cts)
    {
        try { cts.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    private sealed class Sink : IBleSessionSink
    {
        private readonly SupervisedBleSource _owner;
        private readonly RetryBackoff _backoff;

        public Sink(SupervisedBleSource owner, RetryBackoff backoff)
        {
            _owner = owner;
            _backoff = backoff;
        }

        public void ReportScanning()
        {
            _backoff.Reset();
            _owner.SetState(BleAdapterState.Available, $"Scanning ({_owner.CurrentMode})");
        }

        public void Publish(BleAdvertisement advertisement)
        {
            ArgumentNullException.ThrowIfNull(advertisement);
            _owner.Invoke(_owner.AdvertisementReceived, advertisement);
        }
    }
}
