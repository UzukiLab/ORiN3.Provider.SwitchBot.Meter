namespace SwitchBot.Core;

/// <summary>
/// Immutable, internally consistent view of one registered meter (Module "Snapshot", Controller "DeviceStatuses").
/// All values of the temperature group come from the same reception (review D16).
/// While <see cref="IsAlive"/> is false every measured/derived value, <see cref="Rssi"/>, <see cref="Battery"/>
/// and <see cref="Model"/> (and their times) are null; <see cref="LastReceivedUtc"/> is kept (設計書 4.1, review D10).
/// All DateTime values are <see cref="DateTimeKind.Utc"/> (review D15). Temperatures are °C; unit options are applied by the caller.
/// </summary>
public sealed record MeterSnapshot(
    MacAddress Mac,
    bool IsAlive,
    DateTime? LastReceivedUtc,
    double? TemperatureC,
    double? Humidity,
    double? DewPointC,
    double? SaturationDeficitGm3,
    double? SaturationDeficitKPa,
    double? AbsoluteHumidityGm3,
    int? Rssi,
    int? Battery,
    DateTime? BatteryTimeUtc,
    string? Model,
    DateTime? ModelTimeUtc,
    int StaleTimeoutSec,
    DateTime SnapshotTimeUtc);

/// <summary>Entry of the discovered-but-unregistered meter list (Controller "DiscoveredDevices").</summary>
/// <param name="Model">Null until a scan response (active scan) has been seen.</param>
public sealed record DiscoveredMeter(MacAddress Mac, string? Model, int? Rssi, DateTime LastReceivedUtc);

/// <summary>One valid temperature/humidity reception of a registered meter (Module event "Received").
/// Raised once per manufacturer-data advertisement; never for scan-response-only packets.</summary>
public sealed class MeterReceivedEventArgs : EventArgs
{
    public MeterReceivedEventArgs(MacAddress mac, DateTime timeUtc, double temperatureC, double humidity, int? rssi, DerivedValues derived)
    {
        Mac = mac; TimeUtc = timeUtc; TemperatureC = temperatureC; Humidity = humidity; Rssi = rssi; Derived = derived;
    }

    public MacAddress Mac { get; }
    public DateTime TimeUtc { get; }
    public double TemperatureC { get; }
    public double Humidity { get; }
    public int? Rssi { get; }
    public DerivedValues Derived { get; }
}

/// <summary>IsAlive transition (Module event "AliveChanged"). <see cref="TimeUtc"/> is the time the transition was
/// detected (review D11); <see cref="LastReceivedUtc"/> is the last valid reception.</summary>
public sealed class MeterAliveChangedEventArgs : EventArgs
{
    public MeterAliveChangedEventArgs(MacAddress mac, DateTime timeUtc, bool isAlive, DateTime? lastReceivedUtc)
    {
        Mac = mac; TimeUtc = timeUtc; IsAlive = isAlive; LastReceivedUtc = lastReceivedUtc;
    }

    public MacAddress Mac { get; }
    public DateTime TimeUtc { get; }
    public bool IsAlive { get; }
    public DateTime? LastReceivedUtc { get; }
}

public enum ActiveScanRequestReason
{
    /// <summary>First valid reception after registration: battery/model are not known yet.</summary>
    FirstReception,
    /// <summary>Reception resumed after a stale period (設計書 4.1【決定】).</summary>
    Recovered,
}

/// <summary>Asks the host for a short active scan (meaningful on Windows only; Linux is always active).</summary>
public sealed class ActiveScanRequestEventArgs : EventArgs
{
    public ActiveScanRequestEventArgs(MacAddress mac, ActiveScanRequestReason reason) { Mac = mac; Reason = reason; }
    public MacAddress Mac { get; }
    public ActiveScanRequestReason Reason { get; }
}

public enum DiscoveryChangeKind { Added, Updated, Removed }

public enum DiscoveryRemovalReason { None, Expired, Evicted, Registered, NotAMeter }

/// <summary>Raised when an entry is added, its model becomes known/changes, or it is removed.
/// RSSI/time refreshes do not raise events (read the list instead).</summary>
public sealed class DiscoveryChangedEventArgs : EventArgs
{
    public DiscoveryChangedEventArgs(DiscoveryChangeKind kind, DiscoveredMeter meter, DiscoveryRemovalReason removalReason = DiscoveryRemovalReason.None)
    {
        Kind = kind; Meter = meter; RemovalReason = removalReason;
    }

    public DiscoveryChangeKind Kind { get; }
    public DiscoveredMeter Meter { get; }
    public DiscoveryRemovalReason RemovalReason { get; }
}

public enum RejectReason
{
    None,
    /// <summary>Manufacturer data failed validation (see <see cref="MeterAdvertisementObservedEventArgs.ManufacturerError"/>).</summary>
    InvalidData,
    /// <summary>Bytes 0-5 of the manufacturer data differ from the advertiser address (review D6).</summary>
    EmbeddedMacMismatch,
    /// <summary>Known non-meter model, or (unregistered, model unknown) layout does not look like a meter.</summary>
    NotAMeter,
}

/// <summary>Diagnostic event for every report carrying SwitchBot manufacturer data (0x0969) and/or service data (0xFD3D).</summary>
public sealed class MeterAdvertisementObservedEventArgs : EventArgs
{
    public required MacAddress Mac { get; init; }
    public required DateTime TimeUtc { get; init; }
    public required bool IsRegistered { get; init; }
    public required bool IsScanResponse { get; init; }
    public required SwitchBot.Ble.BleScanMode ScanMode { get; init; }
    public int? Rssi { get; init; }
    /// <summary>Decoded manufacturer data when valid.</summary>
    public MeterManufacturerData? Reading { get; init; }
    /// <summary>Null when the report had no SwitchBot manufacturer data.</summary>
    public MeterDataError? ManufacturerError { get; init; }
    public MeterServiceData? Service { get; init; }
    /// <summary>Why the manufacturer data was not used (None if used or absent).</summary>
    public RejectReason Reject { get; init; }
}
