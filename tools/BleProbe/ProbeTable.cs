using System.Globalization;
using System.Text;
using SwitchBot.Core;

namespace BleProbe;

/// <summary>Text table of the latest values per meter (pure formatting, invariant culture).</summary>
internal static class ProbeTable
{
    private const string Format = "{0,-17} {1,-29} {2,6} {3,4} {4,6} {5,7} {6,5} {7,5} {8,-5} {9,6}";

    public static string Render(IReadOnlyList<MeterSnapshot> meters, DateTime nowUtc)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, Format,
            "MAC", "Model", "Temp", "Hum", "DewPt", "SatDef", "RSSI", "Batt", "Alive", "Last"));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, Format,
            "", "", "[C]", "[%]", "[C]", "[g/m3]", "[dBm]", "[%]", "", "[ago]"));
        if (meters.Count == 0)
        {
            sb.AppendLine("(waiting for SwitchBot meters ...)");
            return sb.ToString();
        }
        foreach (var m in meters)
        {
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, Format,
                m.Mac,
                m.Model ?? "-",
                F(m.TemperatureC, "0.0"),
                F(m.Humidity, "0"),
                F(m.DewPointC, "0.0"),
                F(m.SaturationDeficitGm3, "0.00"),
                m.Rssi?.ToString(CultureInfo.InvariantCulture) ?? "-",
                m.Battery?.ToString(CultureInfo.InvariantCulture) ?? "-",
                m.IsAlive ? "yes" : "no",
                m.LastReceivedUtc is DateTime t ? $"{Math.Max(0, (int)(nowUtc - t).TotalSeconds)}s" : "-"));
        }
        return sb.ToString();
    }

    private static string F(double? v, string format) => v?.ToString(format, CultureInfo.InvariantCulture) ?? "-";
}
