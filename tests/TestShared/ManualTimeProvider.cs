namespace SwitchBot.TestShared;

/// <summary>Deterministic clock for tests: wall clock (UTC) and monotonic timestamp advance together.</summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    private DateTimeOffset _utcNow;
    private long _ticks;

    public ManualTimeProvider(DateTimeOffset? start = null)
        => _utcNow = start ?? new DateTimeOffset(2026, 11, 24, 0, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _utcNow;
    public override long GetTimestamp() => _ticks;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public void Advance(TimeSpan by)
    {
        _utcNow += by;
        _ticks += by.Ticks;
    }

    public void AdvanceSeconds(double seconds) => Advance(TimeSpan.FromSeconds(seconds));

    /// <summary>Changes only the wall clock (e.g. NTP correction); monotonic time is unaffected.</summary>
    public void JumpWallClock(TimeSpan by) => _utcNow += by;
}
