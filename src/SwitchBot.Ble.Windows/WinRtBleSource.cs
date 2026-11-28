namespace SwitchBot.Ble.Windows;

/// <summary>
/// Windows backend (設計書 2章): one <c>BluetoothLEAdvertisementWatcher</c> per session. Passive/active is
/// the watcher's ScanningMode, so a mode switch is a stop/start of the watcher (review D12).
/// Adapter absent / radio off / watcher stopped with an error → Unavailable and retry (review D5).
/// </summary>
public sealed class WinRtBleSource : SupervisedBleSource
{
    private readonly IWinBleRuntime _runtime;

    public WinRtBleSource(BleSourceOptions? options) : this(options, new WinRt.WinRtRuntime()) { }

    public WinRtBleSource(BleSourceOptions? options, IWinBleRuntime runtime, TimeProvider? timeProvider = null)
        : base(options, timeProvider)
    {
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
    }

    public override string BackendName => "WinRT";

    public override bool SupportsPassive => true;

    protected override async Task RunSessionAsync(BleScanMode mode, IBleSessionSink sink, CancellationToken cancellationToken)
    {
        var probe = await _runtime.ProbeAdapterAsync(cancellationToken).ConfigureAwait(false);
        if (!probe.Usable) throw new BleAdapterUnavailableException(probe.Reason);

        using var watcher = _runtime.CreateWatcher(mode);
        var stopped = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        int live = 1;
        void OnReceived(WinRawAdvertisement raw)
        {
            if (Volatile.Read(ref live) == 0) return;
            sink.Publish(WinRtReportMapper.ToAdvertisement(raw, mode));
        }
        void OnStopped(string error) => stopped.TrySetResult(error);

        watcher.Received += OnReceived;
        watcher.Stopped += OnStopped;
        try
        {
            try { watcher.Start(); }
            catch (Exception ex) { throw new BleAdapterUnavailableException($"Watcher start failed: {ex.GetType().Name}: {ex.Message}", ex); }
            if (watcher.IsAborted) throw new BleAdapterUnavailableException($"Watcher status after start: {watcher.Status}");

            sink.ReportScanning();
            var error = await stopped.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            throw new BleAdapterUnavailableException($"Watcher stopped: {error}");
        }
        finally
        {
            Volatile.Write(ref live, 0);
            try { watcher.Stop(); }
            catch (Exception ex) { Log($"WinRT: watcher stop failed: {ex.Message}", true); }
            watcher.Received -= OnReceived;
            watcher.Stopped -= OnStopped;
        }
    }
}

/// <summary>Entry point located by SwitchBot.Ble.Loader (well-known name <c>SwitchBot.Ble.Windows.BleSourceFactory</c>).</summary>
public sealed class BleSourceFactory : IBleAdvertisementSourceFactory
{
    public IBleAdvertisementSource Create(BleSourceOptions options) => new WinRtBleSource(options);
}
