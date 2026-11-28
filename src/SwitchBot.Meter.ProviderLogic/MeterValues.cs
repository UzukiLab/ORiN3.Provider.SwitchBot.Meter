using SwitchBot.Core;
using CoreUnits = SwitchBot.Core.Units;

namespace SwitchBot.Meter.ProviderLogic;

/// <summary>What a ThermoHygrometerController Variable returns (one Variable class per kind, 設計書 4章).</summary>
public enum MeterValueKind
{
    Temperature,
    Humidity,
    DewPoint,
    SaturationDeficit,
    AbsoluteHumidity,
    Rssi,
    LastReceived,
    IsAlive,
    Battery,
    Model,
    Snapshot,
}

/// <summary>Model names exposed by the provider (設計書 4章 ModelVariable).</summary>
public static class ModelNames
{
    private static readonly HashSet<string> Meters = new(StringComparer.Ordinal)
    {
        "Meter", "IndoorOutdoorThermoHygrometer", "MeterPlus", "MeterPro", "MeterProCO2",
    };

    public const string Unknown = "Unknown";

    /// <summary>Core model name → provider name: the five meter names stay, anything else is "Unknown"; null stays null.</summary>
    public static string? ToProviderName(string? coreName)
        => coreName is null ? null : Meters.Contains(coreName) ? coreName : Unknown;
}

/// <summary>
/// Converts a <see cref="MeterSnapshot"/> into Variable values. While the meter is stale the registry already
/// returns null for the measured group, RSSI, battery and model (設計書 4.1); LastReceived is kept.
/// Value types: double? / int? / DateTime? (UTC) / bool / string? / Dictionary (Snapshot).
/// </summary>
public static class MeterValues
{
    public static object? Get(MeterSnapshot s, MeterValueKind kind, MeterUnits units) => kind switch
    {
        MeterValueKind.Temperature => CoreUnits.Convert(s.TemperatureC, units.Temperature),
        MeterValueKind.Humidity => s.Humidity,
        MeterValueKind.DewPoint => CoreUnits.Convert(s.DewPointC, units.Temperature),
        MeterValueKind.SaturationDeficit => SaturationDeficit(s, units),
        MeterValueKind.AbsoluteHumidity => s.AbsoluteHumidityGm3,
        MeterValueKind.Rssi => s.Rssi,
        MeterValueKind.LastReceived => s.LastReceivedUtc,
        MeterValueKind.IsAlive => s.IsAlive,
        MeterValueKind.Battery => s.Battery,
        MeterValueKind.Model => ModelNames.ToProviderName(s.Model),
        MeterValueKind.Snapshot => Snapshot(s, units),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>SnapshotVariable: values of one reception as a set (設計書 4章). Keys are Pascal case without blanks.</summary>
    public static Dictionary<string, object?> Snapshot(MeterSnapshot s, MeterUnits units) => new()
    {
        ["IsAlive"] = s.IsAlive,
        ["Time"] = s.LastReceivedUtc,
        ["Temperature"] = CoreUnits.Convert(s.TemperatureC, units.Temperature),
        ["Humidity"] = s.Humidity,
        ["DewPoint"] = CoreUnits.Convert(s.DewPointC, units.Temperature),
        ["SaturationDeficit"] = SaturationDeficit(s, units),
        ["Rssi"] = s.Rssi,
        ["Battery"] = s.Battery,
        ["BatteryTime"] = s.BatteryTimeUtc,
        ["Model"] = ModelNames.ToProviderName(s.Model),
    };

    private static double? SaturationDeficit(MeterSnapshot s, MeterUnits units)
        => units.SaturationDeficit == SaturationDeficitUnit.KiloPascal ? s.SaturationDeficitKPa : s.SaturationDeficitGm3;
}

/// <summary>Event notification dictionaries and list Variable elements (設計書 4章・5章).
/// Keys: Pascal case without blanks (公式の多数派). Lists are object[] of Dictionary (List is not transferable).</summary>
public static class Notifications
{
    public static Dictionary<string, object?> MeasurementReceived(MeterReceivedEventArgs e, MeterUnits units) => new()
    {
        ["Time"] = e.TimeUtc,
        ["Temperature"] = CoreUnits.Convert(e.TemperatureC, units.Temperature),
        ["Humidity"] = e.Humidity,
        ["DewPoint"] = CoreUnits.Convert(e.Derived.DewPointC, units.Temperature),
        ["SaturationDeficit"] = CoreUnits.SaturationDeficit(e.Derived, units.SaturationDeficit),
        ["Rssi"] = e.Rssi,
    };

    public static Dictionary<string, object?> AliveChanged(MeterAliveChangedEventArgs e) => new()
    {
        ["Time"] = e.TimeUtc,
        ["IsAlive"] = e.IsAlive,
        ["LastReceived"] = e.LastReceivedUtc,
    };

    public static Dictionary<string, object?> UnknownDeviceDetected(DiscoveredMeter m) => new()
    {
        ["Time"] = m.LastReceivedUtc,
        ["MacAddress"] = m.Mac.ToString(),
        ["Rssi"] = m.Rssi,
        ["Model"] = ModelNames.ToProviderName(m.Model),
    };

    public static object[] DiscoveredDevices(IEnumerable<DiscoveredMeter> meters)
        => meters.Select(m => (object)new Dictionary<string, object?>
        {
            ["MacAddress"] = m.Mac.ToString(),
            ["Model"] = ModelNames.ToProviderName(m.Model),
            ["Rssi"] = m.Rssi,
            ["LastReceived"] = m.LastReceivedUtc,
        }).ToArray();

    public static object[] DeviceStatuses(IEnumerable<MeterSnapshot> meters)
        => meters.Select(s => (object)new Dictionary<string, object?>
        {
            ["MacAddress"] = s.Mac.ToString(),
            ["IsAlive"] = s.IsAlive,
            ["LastReceived"] = s.LastReceivedUtc,
            ["Rssi"] = s.Rssi,
        }).ToArray();
}
