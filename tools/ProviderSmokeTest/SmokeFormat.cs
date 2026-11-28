using System.Collections;
using System.Globalization;
using System.Text;

namespace ProviderSmokeTest;

/// <summary>Formats ORiN3 values for the console (null, UTC/local times, dictionaries, arrays).</summary>
internal static class SmokeFormat
{
    public static string Value(object? v) => v switch
    {
        null => "null",
        string s => $"\"{s}\"",
        bool b => b ? "true" : "false",
        DateTime d => Time(d),
        double x => x.ToString("0.###", CultureInfo.InvariantCulture),
        float f => f.ToString("0.###", CultureInfo.InvariantCulture),
        IDictionary<string, object?> dict => Dictionary(dict),
        IEnumerable e when v is not string => "[" + string.Join(", ", e.Cast<object?>().Select(Value)) + "]",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => v.ToString() ?? "",
    };

    public static string Dictionary(IDictionary<string, object?> d)
    {
        var sb = new StringBuilder("{");
        bool first = true;
        foreach (var kv in d)
        {
            if (!first) sb.Append(", ");
            first = false;
            sb.Append(kv.Key).Append('=').Append(Value(kv.Value));
        }
        return sb.Append('}').ToString();
    }

    /// <summary>"2026-11-25 10:02:03 (UTC 01:02:03, Kind=Utc)" — the Kind shows how the time arrived over gRPC.</summary>
    public static string Time(DateTime d)
    {
        var utc = d.Kind == DateTimeKind.Local ? d.ToUniversalTime() : d;
        var local = d.Kind == DateTimeKind.Utc ? d.ToLocalTime() : d;
        return string.Create(CultureInfo.InvariantCulture, $"{local:yyyy-MM-dd HH:mm:ss} (UTC {utc:HH:mm:ss}, Kind={d.Kind})");
    }

    public static string Status(int status, bool bluetooth)
    {
        var bits = new List<string>();
        if ((status & 0x1) != 0) bits.Add("alive");
        if ((status & 0x2) != 0) bits.Add(bluetooth ? "scanning" : "receiving");
        if ((status & 0x10000) != 0) bits.Add(bluetooth ? "ADAPTER-ERROR" : "meter-alive");
        return string.Create(CultureInfo.InvariantCulture, $"0x{status:X} ({string.Join(", ", bits)})");
    }
}
