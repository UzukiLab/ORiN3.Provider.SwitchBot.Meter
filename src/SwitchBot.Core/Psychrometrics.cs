namespace SwitchBot.Core;

/// <summary>Derived values for one (temperature, humidity) pair. Full double precision; no rounding (review D18).</summary>
public readonly record struct DerivedValues(
    double SaturationVaporPressureKPa,
    double VaporPressureKPa,
    double SaturationDeficitKPa,
    double SaturationDeficitGm3,
    double AbsoluteHumidityGm3,
    double DewPointC);

/// <summary>
/// Tetens formula as used by the ESP32 system and confirmed against the SwitchBot app (設計書 6章, 仕様書 5章):
/// es = 0.6108·exp(17.27T/(T+237.3)) kPa, ea = es·RH/100, VPD = es−ea,
/// deficit[g/m³] = 216.7·(es−ea)[hPa]/(T+273.15), AH = 216.7·ea[hPa]/(T+273.15),
/// Td = 237.3·ln(ea/0.6108)/(17.27−ln(ea/0.6108)).
/// The over-water form is used below 0 °C too (no ice correction), same as the app comparison basis.
/// </summary>
public static class Psychrometrics
{
    /// <summary>Returns null when the inputs cannot give finite results (RH ≤ 0 or &gt; 100, non-finite T).</summary>
    public static DerivedValues? Compute(double temperatureC, double relativeHumidity)
    {
        if (!double.IsFinite(temperatureC) || !double.IsFinite(relativeHumidity)) return null;
        if (relativeHumidity <= 0 || relativeHumidity > 100) return null;
        if (temperatureC <= -237.3) return null;

        double es = 0.6108 * Math.Exp(17.27 * temperatureC / (temperatureC + 237.3));
        double ea = es * relativeHumidity / 100.0;
        double vpd = es - ea;
        double kelvin = temperatureC + 273.15;
        double deficitGm3 = 216.7 * (vpd * 10.0) / kelvin;
        double absolute = 216.7 * (ea * 10.0) / kelvin;
        double g = Math.Log(ea / 0.6108);
        double dewPoint = 237.3 * g / (17.27 - g);
        return new DerivedValues(es, ea, vpd, deficitGm3, absolute, dewPoint);
    }

    public static double CelsiusToFahrenheit(double celsius) => celsius * 9.0 / 5.0 + 32.0;
}
