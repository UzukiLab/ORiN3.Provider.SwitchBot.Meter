namespace SwitchBot.Ble;

public sealed class BleSourceOptions
{
    /// <summary>Linux adapter name (e.g. "hci0"). Null/empty = first adapter found. Ignored on Windows (review D19/M10).</summary>
    public string? AdapterName { get; init; }

    /// <summary>Retry delays after the adapter became unavailable or scanning stopped unexpectedly;
    /// the last value repeats forever (review D5).</summary>
    public IReadOnlyList<TimeSpan> RetryDelays { get; init; } = RetryBackoff.DefaultDelays;

    /// <summary>Linux: remove cached, unpaired, unconnected SwitchBot device objects at start so that
    /// stale cached properties are not mistaken for fresh data (review D9).</summary>
    public bool RemoveCachedDevicesOnStart { get; init; } = true;

    /// <summary>Optional diagnostic logger (message, isError).</summary>
    public Action<string, bool>? Log { get; init; }
}

/// <summary>Creates a source. Each backend assembly contains exactly one public implementation,
/// located by the loader through the well-known type name <c>SwitchBot.Ble.{Backend}.BleSourceFactory</c>.</summary>
public interface IBleAdvertisementSourceFactory
{
    IBleAdvertisementSource Create(BleSourceOptions options);
}
