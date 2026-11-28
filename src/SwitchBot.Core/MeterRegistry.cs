using SwitchBot.Ble;

namespace SwitchBot.Core;

public sealed class MeterRegistryOptions
{
    public const int MinStaleTimeoutSec = 10;
    public const int MaxStaleTimeoutSec = 86400;
    public const int DefaultStaleTimeoutSec = 300;

    /// <summary>Discovered (unregistered) meters not heard for this long are dropped (review D13). Default 1 h.</summary>
    public TimeSpan DiscoveryRetention { get; init; } = TimeSpan.FromHours(1);

    /// <summary>Maximum number of discovered meters; when full the weakest RSSI is dropped (review D13). Default 64.</summary>
    public int DiscoveryCapacity { get; init; } = 64;

    /// <summary>Receives exceptions thrown by event handlers (they never propagate into the BLE thread).</summary>
    public Action<Exception>? HandlerError { get; init; }
}

/// <summary>
/// Routes advertisements to registered meters, tracks alive/stale state, keeps the discovery list.
/// Thread-safe: one lock guards all state; each registered meter's reading is an immutable record replaced
/// as a whole, so snapshots are consistent. Events are raised after the lock is released, on the calling
/// thread, in the order the state changed (AliveChanged → ActiveScanRequested → Received).
/// Time-based transitions (stale, discovery expiry) are evaluated by <see cref="Tick"/> (call about every
/// second, review D11) and also lazily by every public read, so a read never returns an outdated IsAlive.
/// Staleness uses the monotonic clock (TimeProvider.GetTimestamp); reported times use UTC wall clock.
/// </summary>
public sealed class MeterRegistry
{
    private sealed record Reading(DateTime TimeUtc, long Timestamp, double TemperatureC, double Humidity, int? Rssi, DerivedValues Derived);

    private sealed class Entry
    {
        public required MacAddress Mac { get; init; }
        public required int StaleTimeoutSec { get; init; }
        public bool IsAlive;
        public Reading? Last;
        public int? Battery;
        public DateTime? BatteryTimeUtc;
        public byte? ModelByte;
        public DateTime? ModelTimeUtc;
    }

    private sealed class Discovered
    {
        public required MacAddress Mac { get; init; }
        public byte? ModelByte;
        public int? Rssi;
        public DateTime LastReceivedUtc;
        public long LastTimestamp;
        public DiscoveredMeter ToRecord() => new(Mac, ModelByte is byte m ? MeterModels.GetName(m) : null, Rssi, LastReceivedUtc);
    }

    private readonly object _gate = new();
    private readonly TimeProvider _time;
    private readonly MeterRegistryOptions _options;
    private readonly Dictionary<MacAddress, Entry> _entries = new();
    private readonly Dictionary<MacAddress, Discovered> _discovered = new();
    // Model bytes learned from scan responses of unregistered devices (they may precede the ADV on Windows).
    private readonly Dictionary<MacAddress, (byte Model, long Timestamp)> _modelHints = new();

    public MeterRegistry(MeterRegistryOptions? options = null, TimeProvider? timeProvider = null)
    {
        _options = options ?? new MeterRegistryOptions();
        if (_options.DiscoveryCapacity <= 0) throw new ArgumentOutOfRangeException(nameof(options), "DiscoveryCapacity must be positive.");
        if (_options.DiscoveryRetention <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(options), "DiscoveryRetention must be positive.");
        _time = timeProvider ?? TimeProvider.System;
    }

    public event EventHandler<MeterReceivedEventArgs>? Received;
    public event EventHandler<MeterAliveChangedEventArgs>? AliveChanged;
    public event EventHandler<ActiveScanRequestEventArgs>? ActiveScanRequested;
    public event EventHandler<DiscoveryChangedEventArgs>? DiscoveryChanged;
    public event EventHandler<MeterAdvertisementObservedEventArgs>? AdvertisementObserved;

    public IReadOnlyList<MacAddress> RegisteredMacs
    {
        get { lock (_gate) return _entries.Keys.OrderBy(m => m.Value).ToArray(); }
    }

    public bool IsRegistered(MacAddress mac)
    {
        lock (_gate) return _entries.ContainsKey(mac);
    }

    public void Register(string mac, int staleTimeoutSec = MeterRegistryOptions.DefaultStaleTimeoutSec)
        => Register(MacAddress.Parse(mac), staleTimeoutSec);

    /// <summary>Registers a meter (one ORiN3 Module). Starts with IsAlive=false and all values null; the first valid
    /// reception raises AliveChanged(true) (review D3). Duplicate registration throws (review D6).</summary>
    public void Register(MacAddress mac, int staleTimeoutSec = MeterRegistryOptions.DefaultStaleTimeoutSec)
    {
        if (staleTimeoutSec < MeterRegistryOptions.MinStaleTimeoutSec || staleTimeoutSec > MeterRegistryOptions.MaxStaleTimeoutSec)
            throw new ArgumentOutOfRangeException(nameof(staleTimeoutSec), staleTimeoutSec,
                $"StaleTimeoutSec must be {MeterRegistryOptions.MinStaleTimeoutSec}..{MeterRegistryOptions.MaxStaleTimeoutSec}.");
        var pending = new List<Action>();
        lock (_gate)
        {
            if (_entries.ContainsKey(mac)) throw new InvalidOperationException($"Meter {mac} is already registered.");
            _entries.Add(mac, new Entry { Mac = mac, StaleTimeoutSec = staleTimeoutSec });
            if (_discovered.Remove(mac, out var d))
                Queue(pending, DiscoveryChanged, new DiscoveryChangedEventArgs(DiscoveryChangeKind.Removed, d.ToRecord(), DiscoveryRemovalReason.Registered));
        }
        Raise(pending);
    }

    /// <summary>Removes a meter. No AliveChanged is raised (review D14). Later receptions go to discovery.</summary>
    public bool Unregister(MacAddress mac)
    {
        lock (_gate) return _entries.Remove(mac);
    }

    /// <summary>Processes one report from a backend.</summary>
    public void Process(BleAdvertisement adv)
    {
        ArgumentNullException.ThrowIfNull(adv);
        if (!MeterAdvertisementParser.TryGetSwitchBotPayloads(adv, out var mfg, out var svc)) return;

        var mac = new MacAddress(adv.Address);
        var pending = new List<Action>();
        lock (_gate)
        {
            var nowUtc = _time.GetUtcNow().UtcDateTime;
            var ts = _time.GetTimestamp();
            EvaluateLocked(ts, nowUtc, pending);

            MeterServiceData? service = null;
            if (svc is not null) MeterAdvertisementParser.TryParseServiceData(svc, out service);

            MeterManufacturerData? reading = null;
            MeterDataError? error = null;
            if (mfg is not null) error = MeterAdvertisementParser.ParseManufacturerData(mfg, out reading);

            var reject = RejectReason.None;
            _entries.TryGetValue(mac, out var entry);

            if (entry is not null)
            {
                if (service is not null) ApplyService(entry, service, nowUtc);
                if (mfg is not null)
                {
                    reject = Classify(mac, error!.Value, reading, entry.ModelByte, requireLayout: false);
                    if (reject == RejectReason.None) ApplyReading(entry, reading!, adv.Rssi, nowUtc, ts, pending);
                }
            }
            else
            {
                if (service is not null) ApplyServiceToDiscovery(mac, service, ts, pending);
                if (mfg is not null)
                {
                    byte? hint = _modelHints.TryGetValue(mac, out var h) ? h.Model : null;
                    reject = Classify(mac, error!.Value, reading, hint, requireLayout: true);
                    if (reject == RejectReason.None) UpsertDiscovered(mac, hint, adv.Rssi, nowUtc, ts, pending);
                }
            }

            Queue(pending, AdvertisementObserved, new MeterAdvertisementObservedEventArgs
            {
                Mac = mac,
                TimeUtc = nowUtc,
                IsRegistered = entry is not null,
                IsScanResponse = adv.IsScanResponse,
                ScanMode = adv.ScanMode,
                Rssi = adv.Rssi,
                Reading = reading,
                ManufacturerError = error,
                Service = service,
                Reject = reject,
            });
        }
        Raise(pending);
    }

    /// <summary>Evaluates stale transitions and discovery expiry. Call about once per second.</summary>
    public void Tick()
    {
        var pending = new List<Action>();
        lock (_gate) EvaluateLocked(_time.GetTimestamp(), _time.GetUtcNow().UtcDateTime, pending);
        Raise(pending);
    }

    /// <summary>Scanner stopped (Controller Disconnect, review D4): every alive meter becomes not alive now,
    /// with AliveChanged, instead of waiting for StaleTimeoutSec.</summary>
    public void MarkAllNotAlive()
    {
        var pending = new List<Action>();
        lock (_gate)
        {
            var nowUtc = _time.GetUtcNow().UtcDateTime;
            foreach (var e in _entries.Values.OrderBy(e => e.Mac.Value))
                if (e.IsAlive) SetNotAlive(e, nowUtc, pending);
        }
        Raise(pending);
    }

    public bool TryGetSnapshot(MacAddress mac, out MeterSnapshot? snapshot)
    {
        var pending = new List<Action>();
        lock (_gate)
        {
            var nowUtc = _time.GetUtcNow().UtcDateTime;
            EvaluateLocked(_time.GetTimestamp(), nowUtc, pending);
            snapshot = _entries.TryGetValue(mac, out var e) ? ToSnapshot(e, nowUtc) : null;
        }
        Raise(pending);
        return snapshot is not null;
    }

    public MeterSnapshot GetSnapshot(MacAddress mac)
        => TryGetSnapshot(mac, out var s) ? s! : throw new KeyNotFoundException($"Meter {mac} is not registered.");

    /// <summary>All registered meters ordered by MAC (Controller "DeviceStatuses").</summary>
    public IReadOnlyList<MeterSnapshot> GetAllSnapshots()
    {
        var pending = new List<Action>();
        MeterSnapshot[] result;
        lock (_gate)
        {
            var nowUtc = _time.GetUtcNow().UtcDateTime;
            EvaluateLocked(_time.GetTimestamp(), nowUtc, pending);
            result = _entries.Values.OrderBy(e => e.Mac.Value).Select(e => ToSnapshot(e, nowUtc)).ToArray();
        }
        Raise(pending);
        return result;
    }

    /// <summary>Unregistered SwitchBot meters ordered by MAC (Controller "DiscoveredDevices").</summary>
    public IReadOnlyList<DiscoveredMeter> GetDiscoveredMeters()
    {
        var pending = new List<Action>();
        DiscoveredMeter[] result;
        lock (_gate)
        {
            EvaluateLocked(_time.GetTimestamp(), _time.GetUtcNow().UtcDateTime, pending);
            result = _discovered.Values.OrderBy(d => d.Mac.Value).Select(d => d.ToRecord()).ToArray();
        }
        Raise(pending);
        return result;
    }

    // ---- internals (all *Locked / Apply* methods run under _gate) ----

    private RejectReason Classify(MacAddress mac, MeterDataError error, MeterManufacturerData? reading, byte? knownModel, bool requireLayout)
    {
        if (knownModel is byte m && !MeterModels.IsMeter(m)) return RejectReason.NotAMeter;
        if (error != MeterDataError.None) return RejectReason.InvalidData;
        if (reading!.EmbeddedMac != mac) return RejectReason.EmbeddedMacMismatch;
        if (requireLayout && knownModel is null && !MeterModels.LooksLikeMeterPayload(reading.PayloadLength)) return RejectReason.NotAMeter;
        return RejectReason.None;
    }

    private void ApplyReading(Entry e, MeterManufacturerData r, short? rssi, DateTime nowUtc, long ts, List<Action> pending)
    {
        double humidity = r.Humidity;
        // Validity rules guarantee 1..100 %RH, so the derived values always exist.
        var derived = Psychrometrics.Compute(r.TemperatureC, humidity)!.Value;
        bool first = e.Last is null;
        e.Last = new Reading(nowUtc, ts, r.TemperatureC, humidity, rssi, derived);
        if (!e.IsAlive)
        {
            e.IsAlive = true;
            Queue(pending, AliveChanged, new MeterAliveChangedEventArgs(e.Mac, nowUtc, true, nowUtc));
            Queue(pending, ActiveScanRequested, new ActiveScanRequestEventArgs(e.Mac, first ? ActiveScanRequestReason.FirstReception : ActiveScanRequestReason.Recovered));
        }
        Queue(pending, Received, new MeterReceivedEventArgs(e.Mac, nowUtc, r.TemperatureC, humidity, rssi, derived));
    }

    private static void ApplyService(Entry e, MeterServiceData s, DateTime nowUtc)
    {
        e.ModelByte = s.ModelByte;
        e.ModelTimeUtc = nowUtc;
        if (s.BatteryPercent is int b)
        {
            e.Battery = b;
            e.BatteryTimeUtc = nowUtc;
        }
    }

    private void ApplyServiceToDiscovery(MacAddress mac, MeterServiceData s, long ts, List<Action> pending)
    {
        _modelHints[mac] = (s.ModelByte, ts);
        if (!_discovered.TryGetValue(mac, out var d)) return;
        if (!s.IsMeter)
        {
            _discovered.Remove(mac);
            Queue(pending, DiscoveryChanged, new DiscoveryChangedEventArgs(DiscoveryChangeKind.Removed, d.ToRecord(), DiscoveryRemovalReason.NotAMeter));
            return;
        }
        if (d.ModelByte != s.ModelByte)
        {
            d.ModelByte = s.ModelByte;
            Queue(pending, DiscoveryChanged, new DiscoveryChangedEventArgs(DiscoveryChangeKind.Updated, d.ToRecord()));
        }
    }

    private void UpsertDiscovered(MacAddress mac, byte? model, short? rssi, DateTime nowUtc, long ts, List<Action> pending)
    {
        if (_discovered.TryGetValue(mac, out var d))
        {
            d.Rssi = rssi;
            d.LastReceivedUtc = nowUtc;
            d.LastTimestamp = ts;
            return;
        }
        if (_discovered.Count >= _options.DiscoveryCapacity)
        {
            // Weakest = lowest RSSI (unknown RSSI counts as weakest), ties: least recently heard.
            var weakest = _discovered.Values
                .OrderBy(x => x.Rssi ?? int.MinValue)
                .ThenBy(x => x.LastTimestamp)
                .First();
            if ((rssi ?? int.MinValue) <= (weakest.Rssi ?? int.MinValue)) return;
            _discovered.Remove(weakest.Mac);
            Queue(pending, DiscoveryChanged, new DiscoveryChangedEventArgs(DiscoveryChangeKind.Removed, weakest.ToRecord(), DiscoveryRemovalReason.Evicted));
        }
        d = new Discovered { Mac = mac, ModelByte = model, Rssi = rssi, LastReceivedUtc = nowUtc, LastTimestamp = ts };
        _discovered.Add(mac, d);
        Queue(pending, DiscoveryChanged, new DiscoveryChangedEventArgs(DiscoveryChangeKind.Added, d.ToRecord()));
    }

    private void EvaluateLocked(long ts, DateTime nowUtc, List<Action> pending)
    {
        foreach (var e in _entries.Values)
        {
            if (e.IsAlive && e.Last is not null && Elapsed(e.Last.Timestamp, ts) >= TimeSpan.FromSeconds(e.StaleTimeoutSec))
                SetNotAlive(e, nowUtc, pending);
        }

        List<Discovered>? expired = null;
        foreach (var d in _discovered.Values)
            if (Elapsed(d.LastTimestamp, ts) >= _options.DiscoveryRetention) (expired ??= new()).Add(d);
        if (expired is not null)
        {
            foreach (var d in expired.OrderBy(x => x.Mac.Value))
            {
                _discovered.Remove(d.Mac);
                Queue(pending, DiscoveryChanged, new DiscoveryChangedEventArgs(DiscoveryChangeKind.Removed, d.ToRecord(), DiscoveryRemovalReason.Expired));
            }
        }

        if (_modelHints.Count > 0)
        {
            List<MacAddress>? old = null;
            foreach (var (mac, h) in _modelHints)
                if (Elapsed(h.Timestamp, ts) >= _options.DiscoveryRetention) (old ??= new()).Add(mac);
            if (old is not null) foreach (var mac in old) _modelHints.Remove(mac);
        }
    }

    private void SetNotAlive(Entry e, DateTime nowUtc, List<Action> pending)
    {
        e.IsAlive = false;
        // 設計書 4.1【決定】: battery/model become null and stay null until the next scan response.
        e.Battery = null;
        e.BatteryTimeUtc = null;
        e.ModelByte = null;
        e.ModelTimeUtc = null;
        Queue(pending, AliveChanged, new MeterAliveChangedEventArgs(e.Mac, nowUtc, false, e.Last?.TimeUtc));
    }

    private TimeSpan Elapsed(long from, long to) => TimeSpan.FromSeconds((double)(to - from) / _time.TimestampFrequency);

    private static MeterSnapshot ToSnapshot(Entry e, DateTime nowUtc)
    {
        var r = e.IsAlive ? e.Last : null;
        return new MeterSnapshot(
            e.Mac,
            e.IsAlive,
            e.Last?.TimeUtc,
            r?.TemperatureC,
            r?.Humidity,
            r?.Derived.DewPointC,
            r?.Derived.SaturationDeficitGm3,
            r?.Derived.SaturationDeficitKPa,
            r?.Derived.AbsoluteHumidityGm3,
            r?.Rssi,
            e.IsAlive ? e.Battery : null,
            e.IsAlive ? e.BatteryTimeUtc : null,
            e.IsAlive && e.ModelByte is byte m ? MeterModels.GetName(m) : null,
            e.IsAlive ? e.ModelTimeUtc : null,
            e.StaleTimeoutSec,
            nowUtc);
    }

    private void Queue<T>(List<Action> pending, EventHandler<T>? handler, T args)
    {
        if (handler is null) return;
        pending.Add(() =>
        {
            foreach (var d in handler.GetInvocationList())
            {
                try { ((EventHandler<T>)d)(this, args); }
                catch (Exception ex) { _options.HandlerError?.Invoke(ex); }
            }
        });
    }

    private static void Raise(List<Action> pending)
    {
        foreach (var a in pending) a();
    }
}
