using SwitchBot.Ble;

namespace SwitchBot.Core;

public sealed class ActiveScanSchedulerOptions
{
    /// <summary>Periodic burst interval (設計書 ActiveScanIntervalSec, default 3600). 0 = no periodic bursts.</summary>
    public int IntervalSec { get; init; } = 3600;

    /// <summary>Burst length (ActiveScanDurationSec, default 30). Must be &gt; 0 and &lt; IntervalSec when IntervalSec &gt; 0.</summary>
    public int DurationSec { get; init; } = 30;

    /// <summary>Minimum quiet time between the end of one burst and the start of the next (review D12, default 60).</summary>
    public int MinGapSec { get; init; } = 60;

    /// <summary>Run one burst immediately at start (like the ESP32 boot scan). Default true.</summary>
    public bool BurstOnStart { get; init; } = true;
}

/// <summary>
/// Decides when a passive-capable scanner (Windows) should be in active mode. Pure logic: call
/// <see cref="Evaluate"/> periodically (about 1 s) and apply the returned mode when it changes.
/// Requests (e.g. meter recovered) arriving during a burst are absorbed by it; requests arriving
/// within MinGapSec after a burst are merged into one burst that starts when the gap has elapsed.
/// Not thread-safe; use from the scanner's control loop.
/// </summary>
public sealed class ActiveScanScheduler
{
    private readonly ActiveScanSchedulerOptions _o;
    private readonly TimeProvider _time;
    private readonly long _start;
    private double? _burstUntil;      // seconds since start
    private double? _lastBurstEnd;
    private double? _nextPeriodic;
    private bool _pending;

    public ActiveScanScheduler(ActiveScanSchedulerOptions? options = null, TimeProvider? timeProvider = null)
    {
        _o = options ?? new ActiveScanSchedulerOptions();
        if (_o.IntervalSec < 0) throw new ArgumentOutOfRangeException(nameof(options), "IntervalSec must be >= 0.");
        if (_o.DurationSec <= 0) throw new ArgumentOutOfRangeException(nameof(options), "DurationSec must be > 0.");
        if (_o.IntervalSec > 0 && _o.DurationSec >= _o.IntervalSec) throw new ArgumentOutOfRangeException(nameof(options), "DurationSec must be < IntervalSec.");
        if (_o.MinGapSec < 0) throw new ArgumentOutOfRangeException(nameof(options), "MinGapSec must be >= 0.");
        _time = timeProvider ?? TimeProvider.System;
        _start = _time.GetTimestamp();
        if (_o.IntervalSec > 0) _nextPeriodic = _o.BurstOnStart ? 0 : _o.IntervalSec;
        _pending = _o.BurstOnStart;
    }

    public bool IsBurstActive => _burstUntil is double until && Now() < until;

    /// <summary>Requests one short active burst as soon as allowed.</summary>
    public void Request()
    {
        if (IsBurstActive) return;
        _pending = true;
    }

    public BleScanMode Evaluate()
    {
        double now = Now();
        if (_burstUntil is double until)
        {
            if (now < until) return BleScanMode.Active;
            _lastBurstEnd = until;
            _burstUntil = null;
        }

        bool periodicDue = _nextPeriodic is double next && now >= next;
        if ((_pending || periodicDue) && (_lastBurstEnd is not double end || now - end >= _o.MinGapSec))
        {
            _burstUntil = now + _o.DurationSec;
            _pending = false;
            if (_o.IntervalSec > 0) _nextPeriodic = now + _o.IntervalSec;
            return BleScanMode.Active;
        }
        return BleScanMode.Passive;
    }

    private double Now() => (double)(_time.GetTimestamp() - _start) / _time.TimestampFrequency;
}
