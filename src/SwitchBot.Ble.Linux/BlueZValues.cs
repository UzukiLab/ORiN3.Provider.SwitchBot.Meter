using Tmds.DBus.Protocol;

namespace SwitchBot.Ble.Linux;

/// <summary>
/// D-Bus variant ⇄ plain CLR value conversion (pure). Mapping: integer/bool/double/string as the CLR type,
/// object path and signature as string, variant unwrapped, <c>ay</c> as byte[], other arrays and structs
/// as object?[], dictionaries as <see cref="IReadOnlyDictionary{TKey,TValue}"/> of object → object?.
/// </summary>
public static class BlueZValues
{
    public static object? ToPlain(VariantValue value)
    {
        switch (value.Type)
        {
            case VariantValueType.Byte: return value.GetByte();
            case VariantValueType.Bool: return value.GetBool();
            case VariantValueType.Int16: return value.GetInt16();
            case VariantValueType.UInt16: return value.GetUInt16();
            case VariantValueType.Int32: return value.GetInt32();
            case VariantValueType.UInt32: return value.GetUInt32();
            case VariantValueType.Int64: return value.GetInt64();
            case VariantValueType.UInt64: return value.GetUInt64();
            case VariantValueType.Double: return value.GetDouble();
            case VariantValueType.String: return value.GetString();
            case VariantValueType.ObjectPath: return value.GetObjectPathAsString();
            case VariantValueType.Signature: return value.GetSignature().ToString();
            case VariantValueType.Variant: return ToPlain(value.GetVariantValue());
            case VariantValueType.Array:
                if (value.ItemType == VariantValueType.Byte) return value.GetArray<byte>();
                return Items(value);
            case VariantValueType.Struct:
                return Items(value);
            case VariantValueType.Dictionary:
            {
                var d = new Dictionary<object, object?>(value.Count);
                for (int i = 0; i < value.Count; i++)
                {
                    var kv = value.GetDictionaryEntry(i);
                    if (ToPlain(kv.Key) is { } key) d[key] = ToPlain(kv.Value);
                }
                return d;
            }
            default:
                return null;
        }
    }

    /// <summary>Values allowed in <see cref="IBlueZBus.SetDiscoveryFilterAsync"/>.</summary>
    public static VariantValue ToVariant(object value) => value switch
    {
        string s => VariantValue.String(s),
        bool b => VariantValue.Bool(b),
        short i16 => VariantValue.Int16(i16),
        ushort u16 => VariantValue.UInt16(u16),
        int i32 => VariantValue.Int32(i32),
        uint u32 => VariantValue.UInt32(u32),
        string[] arr => VariantValue.Array(arr),
        _ => throw new NotSupportedException($"Unsupported D-Bus filter value type {value.GetType().Name}."),
    };

    private static object?[] Items(VariantValue value)
    {
        var arr = new object?[value.Count];
        for (int i = 0; i < arr.Length; i++) arr[i] = ToPlain(value.GetItem(i));
        return arr;
    }
}
