using SwitchBot.Ble.Linux;
using Tmds.DBus.Protocol;

namespace SwitchBot.Ble.Tests.Linux;

public class BlueZValuesTests
{
    [Fact]
    public void Scalars_AreConvertedToClrValues()
    {
        Assert.Equal((short)-61, BlueZValues.ToPlain(VariantValue.Int16(-61)));
        Assert.Equal(true, BlueZValues.ToPlain(VariantValue.Bool(true)));
        Assert.Equal("C1:23:45:67:89:AB", BlueZValues.ToPlain(VariantValue.String("C1:23:45:67:89:AB")));
        Assert.Equal((byte)7, BlueZValues.ToPlain(VariantValue.Byte(7)));
        Assert.Equal((ushort)0x0969, BlueZValues.ToPlain(VariantValue.UInt16(0x0969)));
        Assert.Equal(5, BlueZValues.ToPlain(VariantValue.Int32(5)));
        Assert.Equal(5u, BlueZValues.ToPlain(VariantValue.UInt32(5)));
        Assert.Equal(5L, BlueZValues.ToPlain(VariantValue.Int64(5)));
        Assert.Equal(5UL, BlueZValues.ToPlain(VariantValue.UInt64(5)));
        Assert.Equal(1.5, BlueZValues.ToPlain(VariantValue.Double(1.5)));
        Assert.Equal("/org/bluez/hci0", BlueZValues.ToPlain(VariantValue.ObjectPath(new ObjectPath("/org/bluez/hci0"))));
    }

    [Fact]
    public void NestedVariant_IsUnwrapped()
        => Assert.Equal((short)-5, BlueZValues.ToPlain(VariantValue.Variant(VariantValue.Int16(-5))));

    [Fact]
    public void ByteArray_BecomesByteArray()
        => Assert.Equal(BZ.TMfg, BlueZValues.ToPlain(VariantValue.Array(BZ.TMfg)));

    [Fact]
    public void StringArray_BecomesObjectArrayOfStrings()
    {
        var plain = Assert.IsType<object?[]>(BlueZValues.ToPlain(VariantValue.Array(new[] { "a", "b" })));
        Assert.Equal(new object?[] { "a", "b" }, plain);
    }

    [Fact]
    public void ManufacturerData_aqv_BecomesUshortKeyedByteArrays()
    {
        // BlueZ: ManufacturerData is a{qv} with each value a variant holding ay.
        var dict = new Dict<ushort, VariantValue> { [0x0969] = VariantValue.Array(BZ.TMfg) };

        var plain = Assert.IsAssignableFrom<IReadOnlyDictionary<object, object?>>(BlueZValues.ToPlain(dict.AsVariantValue()));

        Assert.Equal(BZ.TMfg, plain[(ushort)0x0969]);
    }

    [Fact]
    public void ServiceData_asv_BecomesStringKeyedByteArrays()
    {
        var dict = new Dict<string, VariantValue> { [BZ.FD3D] = VariantValue.Array(BZ.WSvc) };

        var plain = Assert.IsAssignableFrom<IReadOnlyDictionary<object, object?>>(BlueZValues.ToPlain(dict.AsVariantValue()));

        Assert.Equal(BZ.WSvc, plain[BZ.FD3D]);
    }

    [Fact]
    public void Struct_BecomesObjectArray()
    {
        var plain = Assert.IsType<object?[]>(BlueZValues.ToPlain(VariantValue.Struct(VariantValue.Int32(1), VariantValue.String("x"))));
        Assert.Equal(new object?[] { 1, "x" }, plain);
    }

    [Fact]
    public void ToVariant_SupportsFilterValueTypes()
    {
        Assert.Equal(VariantValueType.String, BlueZValues.ToVariant("le").Type);
        Assert.True(BlueZValues.ToVariant(true).GetBool());
        Assert.Equal((short)-90, BlueZValues.ToVariant((short)-90).GetInt16());
        Assert.Equal((ushort)3, BlueZValues.ToVariant((ushort)3).GetUInt16());
        Assert.Equal(3, BlueZValues.ToVariant(3).GetInt32());
        Assert.Equal(3u, BlueZValues.ToVariant(3u).GetUInt32());
        Assert.Equal(VariantValueType.Array, BlueZValues.ToVariant(new[] { BZ.FD3D }).Type);
        Assert.Throws<NotSupportedException>(() => BlueZValues.ToVariant(1.5m));
    }
}
