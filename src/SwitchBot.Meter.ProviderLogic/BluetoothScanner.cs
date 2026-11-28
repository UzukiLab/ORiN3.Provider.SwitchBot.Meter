using SwitchBot.Ble;
using SwitchBot.Ble.Loader;
using SwitchBot.Core;

namespace SwitchBot.Meter.ProviderLogic;

public sealed class BluetoothScannerSettings
{
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>Control loop period (staleness, passive/active). <see cref="Timeout.InfiniteTimeSpan"/> = tests tick by hand.</summary>
    public TimeSpan TickInterval { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Exceptions thrown by notification handlers (never propagated into the BLE thread).</summary>
    public Action<Exception>? HandlerError { get; init; }

    /// <summary>Diagnostic log of the backend (message, isError).</summary>
    public Action<string, bool>? Log { get; init; }
}

/// <summary>
/// Runtime of one BluetoothController (設計書 3.1) without ORiN3: ConnectAsync = start scanning, DisconnectAsync = stop.
/// Owns the <see cref="MeterRegistry"/> (lives as long as the controller) and, while connected, the backend and the
/// <see cref="MeterScanCoordinator"/>. Routes registry events to the <see cref="MeterChannel"/> of each registered meter.
/// </summary>
public sealed class BluetoothScanner : IAsyncDisposable
{
    private readonly object _gate = new();
    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private readonly BluetoothControllerOptions _options;
    private readonly IBleSourceProvider _sources;
    private readonly BluetoothScannerSettings _settings;
    private readonly MeterRegistry _registry;
    private readonly Dictionary<MacAddress, MeterChannel> _channels = new();
    private readonly HashSet<MacAddress> _announced = new();
    private IBleAdvertisementSource? _source;
    private MeterScanCoordinator? _coordinator;
    private string? _lastAdapterReason;

    public BluetoothScanner(BluetoothControllerOptions options, IBleSourceProvider sourceProvider, BluetoothScannerSettings? settings = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _sources = sourceProvider ?? throw new ArgumentNullException(nameof(sourceProvider));
        _settings = settings ?? new BluetoothScannerSettings();
        _registry = new MeterRegistry(new MeterRegistryOptions { HandlerError = ReportHandlerError }, _settings.TimeProvider);
        _registry.Received += OnReceived;
        _registry.AliveChanged += OnAliveChanged;
        _registry.DiscoveryChanged += OnDiscoveryChanged;
    }

    public static IBleSourceProvider DefaultSourceProvider { get; } = new LoaderBleSourceProvider();

    public BluetoothControllerOptions Options => _options;

    /// <summary>Raised once per MAC (for the life of this scanner) when an unregistered SwitchBot meter is first heard.</summary>
    public event EventHandler<IDictionary<string, object?>>? UnknownDeviceDetected;

    public bool IsScanning
    {
        get { lock (_gate) return _coordinator is not null; }
    }

    public BleAdapterState AdapterState
    {
        get { lock (_gate) return _source?.AdapterState ?? BleAdapterState.Unknown; }
    }

    public string? LastAdapterReason
    {
        get { lock (_gate) return _lastAdapterReason; }
    }

    internal MeterRegistry Registry => _registry;

    /// <summary>bit1 = scanning (connected and the adapter is usable), bit16 = adapter error while connected.</summary>
    public int ComputeStatus(int current)
    {
        bool connected = IsScanning;
        bool adapterError = connected && AdapterState == BleAdapterState.Unavailable;
        return StatusFlags.ForBluetoothController(current, connected && !adapterError, adapterError);
    }

    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        await _connectLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (IsScanning)
                throw new MeterProviderException(ProviderResultCodes.CommunicationAlreadyConnected,
                    "The BluetoothController is already connected (scanning). Call DisconnectAsync first.");

            IBleAdvertisementSource source;
            try
            {
                source = _sources.Create(new BleSourceOptions
                {
                    AdapterName = _options.AdapterName.Length == 0 ? null : _options.AdapterName,
                    Log = _settings.Log,
                });
            }
            catch (Exception ex) when (ex is PlatformNotSupportedException or BleBackendLoadException)
            {
                throw new MeterProviderException(ProviderResultCodes.ScanStartFailed, $"Failed to start scanning: {ex.Message}", ex);
            }

            source.AdapterStateChanged += OnAdapterStateChanged;
            var coordinator = new MeterScanCoordinator(source, _registry, new MeterScanCoordinatorOptions
            {
                ActiveScan = new ActiveScanSchedulerOptions
                {
                    IntervalSec = _options.ActiveScanIntervalSeconds,
                    DurationSec = _options.ActiveScanDurationSeconds,
                },
                TickInterval = _settings.TickInterval,
            }, _settings.TimeProvider);

            try
            {
                await coordinator.StartAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await DisposeSourceAsync(source).ConfigureAwait(false);
                throw new MeterProviderException(ProviderResultCodes.ScanStartFailed,
                    $"Failed to start scanning ({source.BackendName}): {ex.Message}", ex);
            }
            catch
            {
                await DisposeSourceAsync(source).ConfigureAwait(false);
                throw;
            }

            if (source.AdapterState == BleAdapterState.Unavailable)
            {
                string reason;
                lock (_gate) reason = _lastAdapterReason ?? "unknown reason";
                await coordinator.StopAsync(CancellationToken.None).ConfigureAwait(false);
                await DisposeSourceAsync(source).ConfigureAwait(false);
                throw new MeterProviderException(ProviderResultCodes.AdapterUnavailable,
                    $"The Bluetooth adapter is not available ({source.BackendName}): {reason}");
            }

            lock (_gate)
            {
                _source = source;
                _coordinator = coordinator;
            }
        }
        finally
        {
            _connectLock.Release();
        }
    }

    /// <summary>Stops scanning; every registered meter becomes not alive at once (review D4). No-op when not connected.</summary>
    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        await _connectLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            IBleAdvertisementSource? source;
            MeterScanCoordinator? coordinator;
            lock (_gate)
            {
                source = _source;
                coordinator = _coordinator;
                _source = null;
                _coordinator = null;
            }
            if (coordinator is not null) await coordinator.StopAsync(cancellationToken).ConfigureAwait(false);
            if (source is not null) await DisposeSourceAsync(source).ConfigureAwait(false);
        }
        finally
        {
            _connectLock.Release();
        }
    }

    /// <summary>One control step (also run by the internal loop). Without scanning only staleness is evaluated.</summary>
    public async Task TickAsync(CancellationToken cancellationToken = default)
    {
        MeterScanCoordinator? c;
        lock (_gate) c = _coordinator;
        if (c is not null) await c.TickAsync(cancellationToken).ConfigureAwait(false);
        else _registry.Tick();
    }

    /// <summary>Registers one meter (ThermoHygrometerController creation). Duplicate MAC → 0x10100301.</summary>
    public MeterChannel AddMeter(ThermoHygrometerControllerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        lock (_gate)
        {
            if (_channels.ContainsKey(options.MacAddress))
                throw new MeterProviderException(ProviderResultCodes.MeterAlreadyExists,
                    $"A ThermoHygrometerController for {options.MacAddress} already exists under this BluetoothController.");
            var channel = new MeterChannel(this, options);
            _registry.Register(options.MacAddress, options.StaleTimeoutSeconds);
            _channels.Add(options.MacAddress, channel);
            return channel;
        }
    }

    /// <summary>Unregisters a meter (ThermoHygrometerController deletion).</summary>
    public void RemoveMeter(MeterChannel channel)
    {
        ArgumentNullException.ThrowIfNull(channel);
        lock (_gate)
        {
            if (_channels.TryGetValue(channel.MacAddress, out var c) && ReferenceEquals(c, channel))
            {
                _channels.Remove(channel.MacAddress);
                _registry.Unregister(channel.MacAddress);
            }
            channel.Detach();
        }
    }

    /// <summary>DiscoveredDevicesVariable.</summary>
    public object[] GetDiscoveredDevices() => Notifications.DiscoveredDevices(_registry.GetDiscoveredMeters());

    /// <summary>DeviceStatusesVariable.</summary>
    public object[] GetDeviceStatuses() => Notifications.DeviceStatuses(_registry.GetAllSnapshots());

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync().ConfigureAwait(false);
        lock (_gate)
        {
            foreach (var c in _channels.Values) c.Detach();
            _channels.Clear();
        }
    }

    internal MeterSnapshot GetSnapshot(MacAddress mac) => _registry.GetSnapshot(mac);

    internal bool TryGetSnapshot(MacAddress mac, out MeterSnapshot? snapshot) => _registry.TryGetSnapshot(mac, out snapshot);

    internal void ReportHandlerError(Exception ex)
    {
        try { _settings.HandlerError?.Invoke(ex); } catch { /* never throw into the BLE thread */ }
    }

    private MeterChannel? Channel(MacAddress mac)
    {
        lock (_gate) return _channels.TryGetValue(mac, out var c) ? c : null;
    }

    private void OnReceived(object? sender, MeterReceivedEventArgs e) => Channel(e.Mac)?.OnReceived(e);

    private void OnAliveChanged(object? sender, MeterAliveChangedEventArgs e) => Channel(e.Mac)?.OnAliveChanged(e);

    private void OnDiscoveryChanged(object? sender, DiscoveryChangedEventArgs e)
    {
        if (e.Kind != DiscoveryChangeKind.Added) return;
        lock (_gate)
        {
            if (!_announced.Add(e.Meter.Mac)) return;
        }
        var handler = UnknownDeviceDetected;
        if (handler is null) return;
        var n = Notifications.UnknownDeviceDetected(e.Meter);
        foreach (EventHandler<IDictionary<string, object?>> h in handler.GetInvocationList())
        {
            try { h(this, n); }
            catch (Exception ex) { ReportHandlerError(ex); }
        }
    }

    private void OnAdapterStateChanged(object? sender, BleAdapterStateChangedEventArgs e)
    {
        lock (_gate) _lastAdapterReason = e.Reason;
    }

    private async Task DisposeSourceAsync(IBleAdvertisementSource source)
    {
        source.AdapterStateChanged -= OnAdapterStateChanged;
        try { if (source.IsRunning) await source.StopAsync(CancellationToken.None).ConfigureAwait(false); }
        catch (Exception ex) { _settings.Log?.Invoke($"{source.BackendName}: stop failed: {ex.Message}", true); }
        try { await source.DisposeAsync().ConfigureAwait(false); }
        catch (Exception ex) { _settings.Log?.Invoke($"{source.BackendName}: dispose failed: {ex.Message}", true); }
    }
}
