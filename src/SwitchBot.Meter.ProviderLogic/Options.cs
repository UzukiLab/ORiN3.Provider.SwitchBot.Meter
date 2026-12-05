using System.Text.Json;
using SwitchBot.Core;
using CoreUnits = SwitchBot.Core.Units;

namespace SwitchBot.Meter.ProviderLogic;

/// <summary>BluetoothController option (設計書 3.1).</summary>
public sealed record BluetoothControllerOptions
{
    public const string ActiveScanIntervalKey = "Active Scan Interval Seconds";
    public const string ActiveScanDurationKey = "Active Scan Duration Seconds";
    public const string AdapterNameKey = "Adapter Name";

    public const int DefaultActiveScanIntervalSeconds = 3600;
    public const int MaxActiveScanIntervalSeconds = 86400;
    public const int DefaultActiveScanDurationSeconds = 30;
    public const int MaxActiveScanDurationSeconds = 3600;

    /// <summary>Periodic active scan interval (Windows only). 0 = no periodic active scan.</summary>
    public int ActiveScanIntervalSeconds { get; init; } = DefaultActiveScanIntervalSeconds;

    /// <summary>Length of one active scan (Windows only). Must be shorter than the interval when the interval is not 0.</summary>
    public int ActiveScanDurationSeconds { get; init; } = DefaultActiveScanDurationSeconds;

    /// <summary>Linux adapter name ("hci0"); "" = default adapter. Ignored on Windows.</summary>
    public string AdapterName { get; init; } = "";

    public static BluetoothControllerOptions Parse(JsonElement option)
    {
        var r = new OptionReader(option);
        int interval = r.GetInt32(ActiveScanIntervalKey, false, DefaultActiveScanIntervalSeconds, 0, MaxActiveScanIntervalSeconds);
        int duration = r.GetInt32(ActiveScanDurationKey, false, DefaultActiveScanDurationSeconds, 1, MaxActiveScanDurationSeconds);
        var adapter = r.GetString(AdapterNameKey, false, "");
        if (adapter is null)
            throw new MeterProviderException(ProviderResultCodes.JsonInvalidValue, $"Invalid value. \"{AdapterNameKey}\" must be a string.");
        r.Finish();
        if (interval > 0 && duration >= interval)
            throw new MeterProviderException(ProviderResultCodes.JsonInvalidValueRange,
                $"Out of range. \"{ActiveScanDurationKey}\" ({duration}) must be shorter than \"{ActiveScanIntervalKey}\" ({interval}).");
        return new BluetoothControllerOptions { ActiveScanIntervalSeconds = interval, ActiveScanDurationSeconds = duration, AdapterName = adapter.Trim() };
    }
}

/// <summary>Output units of one ThermoHygrometerController (applied to its Variables and Events).</summary>
public readonly record struct MeterUnits(TemperatureUnit Temperature, SaturationDeficitUnit SaturationDeficit);

/// <summary>ThermoHygrometerController option (設計書 3.2).</summary>
public sealed record ThermoHygrometerControllerOptions
{
    public const string MacAddressKey = "MAC Address";
    public const string StaleTimeoutKey = "Stale Timeout Seconds";
    public const string TemperatureUnitKey = "Temperature Unit";
    public const string SaturationDeficitUnitKey = "Saturation Deficit Unit";

    public required MacAddress MacAddress { get; init; }
    public int StaleTimeoutSeconds { get; init; } = MeterRegistryOptions.DefaultStaleTimeoutSec;
    public TemperatureUnit TemperatureUnit { get; init; } = TemperatureUnit.Celsius;
    public SaturationDeficitUnit SaturationDeficitUnit { get; init; } = SaturationDeficitUnit.GramsPerCubicMetre;

    public MeterUnits Units => new(TemperatureUnit, SaturationDeficitUnit);

    public static ThermoHygrometerControllerOptions Parse(JsonElement option)
    {
        var r = new OptionReader(option);
        var macText = r.GetString(MacAddressKey, required: true);
        int stale = r.GetInt32(StaleTimeoutKey, false, MeterRegistryOptions.DefaultStaleTimeoutSec,
            MeterRegistryOptions.MinStaleTimeoutSec, MeterRegistryOptions.MaxStaleTimeoutSec);
        var tu = r.GetEnum(TemperatureUnitKey, CoreUnits.ToOptionString(TemperatureUnit.Celsius),
            CoreUnits.ToOptionString(TemperatureUnit.Celsius), CoreUnits.ToOptionString(TemperatureUnit.Fahrenheit));
        var su = r.GetEnum(SaturationDeficitUnitKey, CoreUnits.ToOptionString(SaturationDeficitUnit.GramsPerCubicMetre),
            CoreUnits.ToOptionString(SaturationDeficitUnit.GramsPerCubicMetre), CoreUnits.ToOptionString(SaturationDeficitUnit.KiloPascal));
        r.Finish();
        // Only the value of "MAC Address" accepts notation variants (設計書 3【決定 2026-11-25】). An invalid value is
        // the common JsonInvalidValue, like any other invalid option value (no provider-specific code).
        if (!MacAddress.TryParse(macText, out var mac))
            throw new MeterProviderException(ProviderResultCodes.JsonInvalidValue,
                $"Invalid \"{MacAddressKey}\": \"{macText}\". Use AA:BB:CC:DD:EE:FF, AA-BB-CC-DD-EE-FF or AABBCCDDEEFF.");
        CoreUnits.TryParseTemperatureUnit(tu, out var t);
        CoreUnits.TryParseSaturationDeficitUnit(su, out var s);
        return new ThermoHygrometerControllerOptions { MacAddress = mac, StaleTimeoutSeconds = stale, TemperatureUnit = t, SaturationDeficitUnit = s };
    }
}

/// <summary>Variables and Events take only "@Version" (設計書 4章・5章).</summary>
public static class NoOptions
{
    public static void Validate(JsonElement option) => new OptionReader(option).Finish();
}
