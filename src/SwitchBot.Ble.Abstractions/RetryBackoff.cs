namespace SwitchBot.Ble;

/// <summary>Retry delay sequence: 1, 2, 5, 10, 10, ... seconds by default (no upper limit on attempts).</summary>
public sealed class RetryBackoff
{
    public static readonly IReadOnlyList<TimeSpan> DefaultDelays =
        new[] { TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10) };

    private readonly IReadOnlyList<TimeSpan> _delays;
    private int _attempt;

    public RetryBackoff(IReadOnlyList<TimeSpan>? delays = null)
    {
        _delays = delays is { Count: > 0 } ? delays : DefaultDelays;
        if (_delays.Any(d => d < TimeSpan.Zero)) throw new ArgumentException("Delays must not be negative.", nameof(delays));
    }

    /// <summary>Number of delays handed out since the last <see cref="Reset"/>.</summary>
    public int Attempt => _attempt;

    public TimeSpan NextDelay()
    {
        var d = _delays[Math.Min(_attempt, _delays.Count - 1)];
        _attempt++;
        return d;
    }

    /// <summary>Call after a successful (re)start.</summary>
    public void Reset() => _attempt = 0;
}
