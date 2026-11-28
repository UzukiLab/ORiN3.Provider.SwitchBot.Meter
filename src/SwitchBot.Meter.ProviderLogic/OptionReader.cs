using System.Globalization;
using System.Text.Json;

namespace SwitchBot.Meter.ProviderLogic;

/// <summary>
/// Reads an ORiN3 JSON option of this provider (設計書 3章). Keys are case-sensitive. Errors use the common
/// ResultCodes of the ORiN3 common manual (Appendix C): missing required key → JsonElementNotFound,
/// wrong JSON type → JsonInvalidValue, out of range → JsonInvalidValueRange, undeclared key → JsonUnknownValue,
/// a key given twice → JsonKeyDuplication. Keys starting with '@' (e.g. "@Version") are left to ORiN3.
/// </summary>
internal sealed class OptionReader
{
    private readonly JsonElement _root;
    private readonly HashSet<string> _declared = new(StringComparer.Ordinal);

    public OptionReader(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            throw new MeterProviderException(ProviderResultCodes.JsonInvalidValue, "The option must be a JSON object.");
        _root = root;
    }

    public string? GetString(string key, bool required, string? defaultValue = null)
    {
        _declared.Add(key);
        if (!TryGet(key, required, out var v)) return defaultValue;
        if (v.ValueKind != JsonValueKind.String)
            throw new MeterProviderException(ProviderResultCodes.JsonInvalidValue, $"Invalid value. \"{key}\" must be a string.");
        return v.GetString();
    }

    public int GetInt32(string key, bool required, int defaultValue, int min, int max)
    {
        _declared.Add(key);
        if (!TryGet(key, required, out var v)) return defaultValue;
        if (v.ValueKind != JsonValueKind.Number || !v.TryGetInt64(out long n))
            throw new MeterProviderException(ProviderResultCodes.JsonInvalidValue, $"Invalid value. \"{key}\" must be an integer.");
        if (n < min || n > max) throw OutOfRange(key, n, min, max);
        return (int)n;
    }

    /// <summary>String restricted to <paramref name="allowed"/> (case-sensitive, like a ^(A|B)$ pattern).</summary>
    public string GetEnum(string key, string defaultValue, params string[] allowed)
    {
        var s = GetString(key, required: false, defaultValue)!;
        if (Array.IndexOf(allowed, s) < 0)
            throw new MeterProviderException(ProviderResultCodes.JsonInvalidValue,
                $"Invalid value. \"{key}\" must be one of {string.Join(", ", allowed.Select(a => $"\"{a}\""))} (case-sensitive). Value: \"{s}\".");
        return s;
    }

    public static MeterProviderException OutOfRange(string key, long value, long min, long max)
        => new(ProviderResultCodes.JsonInvalidValueRange,
            string.Create(CultureInfo.InvariantCulture, $"Out of range. \"{key}\" must be {min}..{max}. Value: {value}."));

    /// <summary>Unknown and duplicate key checks. Call after all Get* calls.</summary>
    public void Finish()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in _root.EnumerateObject())
        {
            if (p.Name.StartsWith('@')) continue;
            if (!_declared.Contains(p.Name))
                throw new MeterProviderException(ProviderResultCodes.JsonUnknownValue,
                    $"Unknown option \"{p.Name}\". Keys are case-sensitive. Known keys: {string.Join(", ", _declared.Select(k => $"\"{k}\""))}.");
        }
        foreach (var p in _root.EnumerateObject())
        {
            if (p.Name.StartsWith('@')) continue;
            if (!seen.Add(p.Name))
                throw new MeterProviderException(ProviderResultCodes.JsonKeyDuplication, $"Option \"{p.Name}\" is specified more than once.");
        }
    }

    private bool TryGet(string key, bool required, out JsonElement value)
    {
        if (_root.TryGetProperty(key, out value)) return true;
        if (required) throw new MeterProviderException(ProviderResultCodes.JsonElementNotFound, $"Required option \"{key}\" is not specified.");
        return false;
    }
}
