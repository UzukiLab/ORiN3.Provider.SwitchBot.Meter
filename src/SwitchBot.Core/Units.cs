namespace SwitchBot.Core;

/// <summary>Output unit for Temperature / DewPoint. Option value "Celsius" (default) or "Fahrenheit" (case-sensitive, 設計書 v0.6 3.2).</summary>
public enum TemperatureUnit
{
    Celsius = 0,
    Fahrenheit = 1,
}

/// <summary>Output unit for SaturationDeficit. Option value "g/m3" (default, ASCII) or "kPa" (= VPD).</summary>
public enum SaturationDeficitUnit
{
    GramsPerCubicMetre = 0,
    KiloPascal = 1,
}

/// <summary>Unit option parsing and conversion. Conversion is applied after computing in °C (設計書 6章).</summary>
public static class Units
{
    public static bool TryParseTemperatureUnit(string? text, out TemperatureUnit unit)
    {
        switch (text)
        {
            case "Celsius": unit = TemperatureUnit.Celsius; return true;
            case "Fahrenheit": unit = TemperatureUnit.Fahrenheit; return true;
            default: unit = default; return false;
        }
    }

    public static bool TryParseSaturationDeficitUnit(string? text, out SaturationDeficitUnit unit)
    {
        switch (text)
        {
            case "g/m3": unit = SaturationDeficitUnit.GramsPerCubicMetre; return true;
            case "kPa": unit = SaturationDeficitUnit.KiloPascal; return true;
            default: unit = default; return false;
        }
    }

    public static string ToOptionString(TemperatureUnit unit) => unit == TemperatureUnit.Fahrenheit ? "Fahrenheit" : "Celsius";

    public static string ToOptionString(SaturationDeficitUnit unit) => unit == SaturationDeficitUnit.KiloPascal ? "kPa" : "g/m3";

    public static double Convert(double celsius, TemperatureUnit unit)
        => unit == TemperatureUnit.Fahrenheit ? Psychrometrics.CelsiusToFahrenheit(celsius) : celsius;

    public static double? Convert(double? celsius, TemperatureUnit unit)
        => celsius is double c ? Convert(c, unit) : null;

    public static double SaturationDeficit(DerivedValues values, SaturationDeficitUnit unit)
        => unit == SaturationDeficitUnit.KiloPascal ? values.SaturationDeficitKPa : values.SaturationDeficitGm3;
}
