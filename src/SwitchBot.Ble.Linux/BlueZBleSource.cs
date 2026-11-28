namespace SwitchBot.Ble.Linux;

/// <summary>
/// Linux backend (設計書 2章【決定】): BlueZ discovery over D-Bus, always active (BlueZ cannot do passive with the
/// standard API), filter Transport=le + DuplicateData=true so that every packet is reported.
/// One session = one bus connection: subscribe → GetManagedObjects → select adapter → remove cached SwitchBot
/// devices → SetDiscoveryFilter → StartDiscovery. The session ends (→ Unavailable + retry) when the adapter is
/// powered off or removed, discovery stays off longer than <see cref="DiscoveryRestartGrace"/>, or bluetoothd/the bus goes away.
/// </summary>
public sealed class BlueZBleSource : SupervisedBleSource
{
    private readonly Func<IBlueZBus> _busFactory;

    public BlueZBleSource(BleSourceOptions? options) : this(options, () => new DBus.BlueZDBusBus(null)) { }

    public BlueZBleSource(BleSourceOptions? options, Func<IBlueZBus> busFactory, TimeProvider? timeProvider = null)
        : base(options, timeProvider)
    {
        _busFactory = busFactory ?? throw new ArgumentNullException(nameof(busFactory));
    }

    public override string BackendName => "BlueZ";

    public override bool SupportsPassive => false;

    /// <summary>How long Discovering=false may last before the session is restarted (BlueZ pauses discovery briefly, e.g. while connecting).</summary>
    public TimeSpan DiscoveryRestartGrace { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>The discovery filter (設計書 2章).</summary>
    public static IReadOnlyDictionary<string, object> DiscoveryFilter { get; } = new Dictionary<string, object>
    {
        ["Transport"] = "le",
        ["DuplicateData"] = true,
    };

    protected override async Task RunSessionAsync(BleScanMode mode, IBleSessionSink sink, CancellationToken cancellationToken)
    {
        await using var bus = _busFactory();
        var session = new Session(this, sink);

        try { await bus.ConnectAsync(cancellationToken).ConfigureAwait(false); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new BleAdapterUnavailableException($"D-Bus system bus is not reachable: {ex.Message}", ex);
        }
        await bus.SubscribeAsync(session, cancellationToken).ConfigureAwait(false);

        IReadOnlyList<BlueZObject> objects;
        try { objects = await bus.GetManagedObjectsAsync(cancellationToken).ConfigureAwait(false); }
        catch (BlueZException ex) when (ex.ErrorName is BlueZNames.ErrorServiceUnknown or BlueZNames.ErrorNameHasNoOwner)
        {
            throw new BleAdapterUnavailableException($"bluetoothd (org.bluez) is not running: {ex.Message}", ex);
        }
        catch (BlueZException ex)
        {
            throw new BleAdapterUnavailableException($"GetManagedObjects failed: {ex.ErrorName}: {ex.Message}", ex);
        }

        var adapter = BlueZObjects.SelectAdapter(objects, Options.AdapterName);
        if (!adapter.Found) throw new BleAdapterUnavailableException(adapter.Reason);
        string name = BlueZPaths.AdapterName(adapter.Path);
        if (!adapter.Powered) throw new BleAdapterUnavailableException($"Bluetooth adapter {name} is powered off.");

        if (Options.RemoveCachedDevicesOnStart)
        {
            foreach (var dev in BlueZObjects.CachedSwitchBotDevices(objects, adapter.Path))
            {
                try { await bus.RemoveDeviceAsync(adapter.Path, dev, cancellationToken).ConfigureAwait(false); }
                catch (BlueZException ex) { Log($"BlueZ: RemoveDevice {dev} failed: {ex.ErrorName}: {ex.Message}", false); }
            }
        }

        session.Activate(adapter.Path);
        try { await bus.SetDiscoveryFilterAsync(adapter.Path, DiscoveryFilter, cancellationToken).ConfigureAwait(false); }
        catch (BlueZException ex)
        {
            throw new BleAdapterUnavailableException($"SetDiscoveryFilter failed on {name}: {ex.ErrorName}: {ex.Message}", ex);
        }

        bool started;
        try
        {
            await bus.StartDiscoveryAsync(adapter.Path, cancellationToken).ConfigureAwait(false);
            started = true;
        }
        catch (BlueZException ex) when (ex.ErrorName == BlueZNames.ErrorInProgress)
        {
            Log($"BlueZ: discovery already in progress on {name}; continuing.", false);
            started = true;
        }
        catch (BlueZException ex)
        {
            throw new BleAdapterUnavailableException($"StartDiscovery failed on {name}: {ex.ErrorName}: {ex.Message}", ex);
        }

        try
        {
            sink.ReportScanning();
            var reason = await session.Failure.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            throw new BleAdapterUnavailableException(reason);
        }
        finally
        {
            session.Deactivate();
            if (started)
            {
                try
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                    await bus.StopDiscoveryAsync(adapter.Path, timeout.Token).ConfigureAwait(false);
                }
                catch (Exception ex) { Log($"BlueZ: StopDiscovery on {name} failed: {ex.Message}", false); }
            }
        }
    }

    /// <summary>Signal handler of one session. Signals arrive on the D-Bus reader thread.</summary>
    private sealed class Session : IBlueZSignalHandler
    {
        private readonly BlueZBleSource _owner;
        private readonly IBleSessionSink _sink;
        private readonly object _gate = new();
        private string? _adapterPath;
        private BlueZDeviceTracker? _tracker;
        private CancellationTokenSource? _grace;

        public Session(BlueZBleSource owner, IBleSessionSink sink)
        {
            _owner = owner;
            _sink = sink;
        }

        public TaskCompletionSource<string> Failure { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Activate(string adapterPath)
        {
            lock (_gate)
            {
                _tracker = new BlueZDeviceTracker(adapterPath);
                _adapterPath = adapterPath;
            }
        }

        public void Deactivate()
        {
            lock (_gate)
            {
                _adapterPath = null;
                _tracker = null;
                _grace?.Cancel();
                _grace = null;
            }
        }

        public void OnInterfacesAdded(string path, IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> interfaces)
        {
            BleAdvertisement? adv;
            lock (_gate) adv = _tracker?.OnInterfacesAdded(path, interfaces, Now);
            if (adv is not null) _sink.Publish(adv);
        }

        public void OnInterfacesRemoved(string path, IReadOnlyList<string> interfaces)
        {
            lock (_gate)
            {
                if (_adapterPath is null) return;
                if (path == _adapterPath && interfaces.Contains(BlueZNames.Adapter1))
                {
                    Fail($"Bluetooth adapter {BlueZPaths.AdapterName(path)} was removed.");
                    return;
                }
                _tracker?.OnInterfacesRemoved(path, interfaces);
            }
        }

        public void OnPropertiesChanged(string path, string @interface, IReadOnlyDictionary<string, object?> changed)
        {
            BleAdvertisement? adv;
            lock (_gate)
            {
                if (_adapterPath is null) return;
                if (path == _adapterPath)
                {
                    if (@interface == BlueZNames.Adapter1) OnAdapterChanged(changed);
                    return;
                }
                adv = _tracker?.OnPropertiesChanged(path, @interface, changed, Now);
            }
            if (adv is not null) _sink.Publish(adv);
        }

        public void OnDisconnected(string reason)
        {
            lock (_gate) if (_adapterPath is not null) Fail(reason);
        }

        private DateTime Now => _owner.Time.GetUtcNow().UtcDateTime;

        private void OnAdapterChanged(IReadOnlyDictionary<string, object?> changed)
        {
            string name = BlueZPaths.AdapterName(_adapterPath!);
            if (changed.TryGetValue("Powered", out var p) && p is false)
            {
                Fail($"Bluetooth adapter {name} was powered off.");
                return;
            }
            if (changed.TryGetValue("Discovering", out var d))
            {
                if (d is false && _grace is null)
                {
                    var grace = _owner.DiscoveryRestartGrace;
                    var cts = _grace = new CancellationTokenSource();
                    _ = Task.Delay(grace, _owner.Time, cts.Token).ContinueWith(
                        t => { if (!t.IsCanceled) Fail($"Discovery on {name} stopped (Discovering=false) and did not resume within {grace.TotalSeconds:0.#} s."); },
                        CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                }
                else if (d is true && _grace is not null)
                {
                    _grace.Cancel();
                    _grace = null;
                }
            }
        }

        private void Fail(string reason) => Failure.TrySetResult(reason);
    }
}

/// <summary>Entry point located by SwitchBot.Ble.Loader (well-known name <c>SwitchBot.Ble.Linux.BleSourceFactory</c>).</summary>
public sealed class BleSourceFactory : IBleAdvertisementSourceFactory
{
    public IBleAdvertisementSource Create(BleSourceOptions options) => new BlueZBleSource(options);
}
