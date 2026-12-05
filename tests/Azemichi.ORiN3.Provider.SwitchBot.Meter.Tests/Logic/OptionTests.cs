using System.Text.Json;
using SwitchBot.Core;
using SwitchBot.Meter.ProviderLogic;

namespace Azemichi.ORiN3.Provider.SwitchBot.Meter.Tests.Logic;

internal static class J
{
    public static JsonElement Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }

    public static MeterProviderException Fails(Action a) => Assert.Throws<MeterProviderException>(a);
}

/// <summary>機能: BluetoothController の option（設計書 3.1。キーは大文字小文字を区別、共通マニュアル付録Cのエラーコード）</summary>
public class BluetoothControllerOptionsTests
{
    [Fact]
    public void Version_だけなら既定値()
    {
        var o = BluetoothControllerOptions.Parse(J.Parse("""{"@Version":"0.1.0"}"""));
        Assert.Equal(3600, o.ActiveScanIntervalSeconds);
        Assert.Equal(30, o.ActiveScanDurationSeconds);
        Assert.Equal("", o.AdapterName);
    }

    [Fact]
    public void すべて指定()
    {
        var o = BluetoothControllerOptions.Parse(J.Parse(
            """{"@Version":"0.1.0","Active Scan Interval Seconds":600,"Active Scan Duration Seconds":10,"Adapter Name":"hci1"}"""));
        Assert.Equal(600, o.ActiveScanIntervalSeconds);
        Assert.Equal(10, o.ActiveScanDurationSeconds);
        Assert.Equal("hci1", o.AdapterName);
    }

    [Fact]
    public void 間隔0は定期アクティブスキャンなし_長さの上限だけ見る()
    {
        var o = BluetoothControllerOptions.Parse(J.Parse("""{"Active Scan Interval Seconds":0,"Active Scan Duration Seconds":3600}"""));
        Assert.Equal(0, o.ActiveScanIntervalSeconds);
        Assert.Equal(3600, o.ActiveScanDurationSeconds);
    }

    [Theory]
    [InlineData("""{"Active Scan Interval Seconds":-1}""")]
    [InlineData("""{"Active Scan Interval Seconds":86401}""")]
    [InlineData("""{"Active Scan Duration Seconds":0}""")]
    [InlineData("""{"Active Scan Duration Seconds":3601}""")]
    [InlineData("""{"Active Scan Interval Seconds":60,"Active Scan Duration Seconds":60}""")]
    [InlineData("""{"Active Scan Interval Seconds":20}""")] // 既定の長さ 30 秒 ≥ 間隔
    public void 範囲外は_JsonInvalidValueRange(string json)
        => Assert.Equal(ProviderResultCodes.JsonInvalidValueRange, J.Fails(() => BluetoothControllerOptions.Parse(J.Parse(json))).ResultCode);

    [Theory]
    [InlineData("""{"Active Scan Interval Seconds":"600"}""")]
    [InlineData("""{"Active Scan Interval Seconds":1.5}""")]
    [InlineData("""{"Active Scan Interval Seconds":null}""")]
    [InlineData("""{"Adapter Name":1}""")]
    [InlineData("""{"Adapter Name":null}""")]
    public void 型が違えば_JsonInvalidValue(string json)
        => Assert.Equal(ProviderResultCodes.JsonInvalidValue, J.Fails(() => BluetoothControllerOptions.Parse(J.Parse(json))).ResultCode);

    [Theory]
    [InlineData("""{"active scan interval seconds":600}""")]
    [InlineData("""{"ActiveScanIntervalSec":600}""")]
    [InlineData("""{"Adapter":"hci0"}""")]
    public void 不明なキー_大文字小文字違いを含む_は_JsonUnknownValue(string json)
    {
        var ex = J.Fails(() => BluetoothControllerOptions.Parse(J.Parse(json)));
        Assert.Equal(ProviderResultCodes.JsonUnknownValue, ex.ResultCode);
    }

    [Fact]
    public void 同じキーが2回は_JsonKeyDuplication()
        => Assert.Equal(ProviderResultCodes.JsonKeyDuplication,
            J.Fails(() => BluetoothControllerOptions.Parse(J.Parse("""{"Adapter Name":"a","Adapter Name":"b"}"""))).ResultCode);

    [Fact]
    public void オブジェクトでなければ_JsonInvalidValue()
        => Assert.Equal(ProviderResultCodes.JsonInvalidValue, J.Fails(() => BluetoothControllerOptions.Parse(J.Parse("[]"))).ResultCode);

    [Fact]
    public void アットマークで始まるキーは無視_検証は_ORiN3_側()
    {
        var o = BluetoothControllerOptions.Parse(J.Parse("""{"@Version":"0.1.0","@DBG_DeadLine":"x"}"""));
        Assert.Equal(3600, o.ActiveScanIntervalSeconds);
    }

    [Fact]
    public void エラーメッセージにキー名が入る()
    {
        var ex = J.Fails(() => BluetoothControllerOptions.Parse(J.Parse("""{"Active Scan Interval Seconds":-5}""")));
        Assert.Contains("Active Scan Interval Seconds", ex.Message);
    }
}

/// <summary>機能: ThermoHygrometerController の option（設計書 3.2）</summary>
public class ThermoHygrometerControllerOptionsTests
{
    [Fact]
    public void MAC_だけなら既定値()
    {
        var o = ThermoHygrometerControllerOptions.Parse(J.Parse("""{"@Version":"0.1.0","MAC Address":"C1:23:45:67:89:AB"}"""));
        Assert.Equal(MacAddress.Parse("C1:23:45:67:89:AB"), o.MacAddress);
        Assert.Equal(300, o.StaleTimeoutSeconds);
        Assert.Equal(TemperatureUnit.Celsius, o.TemperatureUnit);
        Assert.Equal(SaturationDeficitUnit.GramsPerCubicMetre, o.SaturationDeficitUnit);
    }

    [Fact]
    public void すべて指定()
    {
        var o = ThermoHygrometerControllerOptions.Parse(J.Parse(
            """{"MAC Address":"c1-23-45-67-89-ab","Stale Timeout Seconds":60,"Temperature Unit":"Fahrenheit","Saturation Deficit Unit":"kPa"}"""));
        Assert.Equal("C1:23:45:67:89:AB", o.MacAddress.ToString());
        Assert.Equal(60, o.StaleTimeoutSeconds);
        Assert.Equal(TemperatureUnit.Fahrenheit, o.TemperatureUnit);
        Assert.Equal(SaturationDeficitUnit.KiloPascal, o.SaturationDeficitUnit);
    }

    [Theory]
    [InlineData("C1:23:45:67:89:AB")]
    [InlineData("c1:23:45:67:89:ab")]
    [InlineData("C1-23-45-67-89-AB")]
    [InlineData("c123456789ab")]
    [InlineData(" C123456789AB ")]
    public void MAC_の値だけは表記ゆれを受け付ける(string mac)
    {
        var o = ThermoHygrometerControllerOptions.Parse(J.Parse($$"""{"MAC Address":"{{mac}}"}"""));
        Assert.Equal("C1:23:45:67:89:AB", o.MacAddress.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("C1:23:45:67:89")]
    [InlineData("C1:23-45:67:89:AB")]
    [InlineData("G1:23:45:67:89:AB")]
    [InlineData("C1.23.45.67.89.AB")]
    public void MAC_の形式が不正なら共通コード_JsonInvalidValue(string mac)
    {
        // An invalid option value: the common code, as the official providers do for an invalid "IP Address".
        var ex = J.Fails(() => ThermoHygrometerControllerOptions.Parse(J.Parse($$"""{"MAC Address":"{{mac}}"}""")));
        Assert.Equal(0x10000601, ex.ResultCode);
        Assert.Equal(ProviderResultCodes.JsonInvalidValue, ex.ResultCode);
        Assert.Contains("MAC Address", ex.Message);
    }

    [Fact]
    public void MAC_が無ければ_JsonElementNotFound()
        => Assert.Equal(ProviderResultCodes.JsonElementNotFound,
            J.Fails(() => ThermoHygrometerControllerOptions.Parse(J.Parse("""{"@Version":"0.1.0"}"""))).ResultCode);

    [Fact]
    public void MAC_キーの大文字小文字が違えば不明キーではなく必須欠落が先()
        => Assert.Equal(ProviderResultCodes.JsonElementNotFound,
            J.Fails(() => ThermoHygrometerControllerOptions.Parse(J.Parse("""{"Mac Address":"C1:23:45:67:89:AB"}"""))).ResultCode);

    [Fact]
    public void MAC_が文字列でなければ_JsonInvalidValue()
        => Assert.Equal(ProviderResultCodes.JsonInvalidValue,
            J.Fails(() => ThermoHygrometerControllerOptions.Parse(J.Parse("""{"MAC Address":123}"""))).ResultCode);

    [Theory]
    [InlineData("celsius")]
    [InlineData("C")]
    [InlineData("F")]
    [InlineData("Kelvin")]
    public void 温度単位は列挙値のみ_大文字小文字を区別(string unit)
        => Assert.Equal(ProviderResultCodes.JsonInvalidValue,
            J.Fails(() => ThermoHygrometerControllerOptions.Parse(J.Parse($$"""{"MAC Address":"C123456789AB","Temperature Unit":"{{unit}}"}"""))).ResultCode);

    [Theory]
    [InlineData("G/M3")]
    [InlineData("kpa")]
    [InlineData("g/m³")]
    public void 飽差単位は列挙値のみ_大文字小文字を区別(string unit)
        => Assert.Equal(ProviderResultCodes.JsonInvalidValue,
            J.Fails(() => ThermoHygrometerControllerOptions.Parse(J.Parse($$"""{"MAC Address":"C123456789AB","Saturation Deficit Unit":"{{unit}}"}"""))).ResultCode);

    [Theory]
    [InlineData(9)]
    [InlineData(86401)]
    public void 途絶判定の範囲外は_JsonInvalidValueRange(int sec)
        => Assert.Equal(ProviderResultCodes.JsonInvalidValueRange,
            J.Fails(() => ThermoHygrometerControllerOptions.Parse(J.Parse($$"""{"MAC Address":"C123456789AB","Stale Timeout Seconds":{{sec}}}"""))).ResultCode);

    [Theory]
    [InlineData(10)]
    [InlineData(86400)]
    public void 途絶判定の境界値は受け付ける(int sec)
        => Assert.Equal(sec, ThermoHygrometerControllerOptions.Parse(J.Parse($$"""{"MAC Address":"C123456789AB","Stale Timeout Seconds":{{sec}}}""")).StaleTimeoutSeconds);

    [Fact]
    public void 不明なキーは_JsonUnknownValue()
        => Assert.Equal(ProviderResultCodes.JsonUnknownValue,
            J.Fails(() => ThermoHygrometerControllerOptions.Parse(J.Parse("""{"MAC Address":"C123456789AB","TemperatureUnit":"Celsius"}"""))).ResultCode);
}

/// <summary>機能: Variable / Event の option は @Version のみ（設計書 4章・5章）</summary>
public class NoOptionsTests
{
    [Fact]
    public void Version_だけなら通る() => NoOptions.Validate(J.Parse("""{"@Version":"0.1.0"}"""));

    [Fact]
    public void 空でも通る() => NoOptions.Validate(J.Parse("{}"));

    [Fact]
    public void 単位は親の_Controller_に置くので_Variable_では不明キー()
        => Assert.Equal(ProviderResultCodes.JsonUnknownValue,
            J.Fails(() => NoOptions.Validate(J.Parse("""{"@Version":"0.1.0","Temperature Unit":"Celsius"}"""))).ResultCode);
}
