using SwitchBot.Ble;

namespace SwitchBot.Core;

public sealed class MeterScanCoordinatorOptions
{
    /// <summary>Periodic / on-request active bursts (Windows only; 設計書 3.1).</summary>
    public ActiveScanSchedulerOptions ActiveScan { get; init; } = new();

    /// <summary>Scan actively all the time (diagnostics, BleProbe --active). Backends without passive support are always active anyway.</summary>
    public bool AlwaysActive { get; init; }

    /// <summary>Period of <see cref="MeterScanCoordinator.TickAsync"/> (registry staleness + scheduler). Default 1 s (review D11).
    /// <see cref="Timeout.InfiniteTimeSpan"/> disables the internal loop (the caller ticks).</summary>
    public TimeSpan TickInterval { get; init; } = TimeSpan.FromSeconds(1);
}

/// <summary>
/// Wires one <see cref="IBleAdvertisementSource"/> to a <see cref="MeterRegistry"/> — the scanning half of the
/// future BluetoothController (設計書 3.1), without ORiN3:
/// <list type="bullet">
/// <item>every report → <see cref="MeterRegistry.Process"/>;</item>
/// <item>every tick → <see cref="MeterRegistry.Tick"/> and, on passive-capable backends, the <see cref="ActiveScanScheduler"/>
/// decides passive/active (start-up burst, periodic bursts, bursts requested by the registry on first reception / recovery);</item>
/// <item>stop → source stopped and all meters marked not alive at once (review D4).</item>
/// </list>
/// </summary>
public sealed class MeterScanCoordinator : IAsyncDisposable
{
    private readonly IBleAdvertisementSource _source;
    private readonly MeterRegistry _registry;
    private readonly MeterScanCoordinatorOptions _options;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private readonly SemaphoreSlim _tickLock = new(1, 1);
    private ActiveScanScheduler? _scheduler;
    private CancellationTokenSource? _loopCts;
    private Task? _loop;
    private bool _running;
    private BleScanMode _mode;

    public MeterScanCoordinator(IBleAdvertisementSource source, MeterRegistry registry, MeterScanCoordinatorOptions? options = null, TimeProvider? timeProvider = null)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _options = options ?? new MeterScanCoordinatorOptions();
        _time = timeProvider ?? TimeProvider.System;
    }

    public bool IsRunning
    {
        get { lock (_gate) return _running; }
    }

    /// <summary>The mode last requested from the source.</summary>
    public BleScanMode RequestedMode
    {
        get { lock (_gate) return _mode; }
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        BleScanMode mode;
        lock (_gate)
        {
            if (_running) throw new InvalidOperationException("The coordinator is already running.");
            _running = true;
            bool usePassive = _source.SupportsPassive && !_options.AlwaysActive;
            _scheduler = usePassive ? new ActiveScanScheduler(_options.ActiveScan, _time) : null;
            mode = _mode = _scheduler?.Evaluate() ?? BleScanMode.Active;
        }

        _source.AdvertisementReceived += OnAdvertisement;
        _registry.ActiveScanRequested += OnActiveScanRequested;
        try
        {
            await _source.StartAsync(mode, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            Detach();
            lock (_gate) _running = false;
            throw;
        }

        if (_options.TickInterval != Timeout.InfiniteTimeSpan)
        {
            var cts = _loopCts = new CancellationTokenSource();
            _loop = Task.Run(() => LoopAsync(cts.Token));
        }
    }

    /// <summary>One control step: staleness, then passive/active decision. Called by the internal loop or by the host.</summary>
    public async Task TickAsync(CancellationToken cancellationToken = default)
    {
        await _tickLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _registry.Tick();
            BleScanMode? change = null;
            lock (_gate)
            {
                if (!_running || _scheduler is null) return;
                var m = _scheduler.Evaluate();
                if (m != _mode) change = _mode = m;
            }
            if (change is BleScanMode newMode) await _source.SetModeAsync(newMode, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _tickLock.Release();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (!_running) return;
            _running = false;
        }
        _loopCts?.Cancel();
        if (_loop is not null)
        {
            try { await _loop.ConfigureAwait(false); } catch (OperationCanceledException) { }
        }
        _loopCts?.Dispose();
        _loopCts = null;
        _loop = null;
        Detach();
        await _source.StopAsync(cancellationToken).ConfigureAwait(false);
        _registry.MarkAllNotAlive();
    }

    public async ValueTask DisposeAsync() => await StopAsync().ConfigureAwait(false);

    private async Task LoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(_options.TickInterval, _time);
        while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
        {
            try { await TickAsync(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception) { /* a failing SetMode is retried on the next tick; the source reports adapter problems itself */ }
        }
    }

    private void Detach()
    {
        _source.AdvertisementReceived -= OnAdvertisement;
        _registry.ActiveScanRequested -= OnActiveScanRequested;
    }

    private void OnAdvertisement(object? sender, BleAdvertisement adv) => _registry.Process(adv);

    private void OnActiveScanRequested(object? sender, ActiveScanRequestEventArgs e)
    {
        lock (_gate) _scheduler?.Request();
    }
}
