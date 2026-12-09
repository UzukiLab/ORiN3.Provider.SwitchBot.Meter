using SwitchBot.Core;
using SwitchBot.Meter.ProviderLogic;

namespace UzukiLab.ORiN3.Provider.SwitchBot.Meter.Tests.Logic;

/// <summary>機能: GetStatusAsync のビット（設計書 3.1 / 3.2）</summary>
public class StatusFlagsTests
{
    [Theory]
    [InlineData(false, false, 0x1)]
    [InlineData(true, false, 0x3)]
    [InlineData(false, true, 0x10001)]
    [InlineData(true, true, 0x10003)]
    public void BluetoothController_bit1_スキャン中_bit16_アダプター異常(bool scanning, bool adapterError, int expected)
        => Assert.Equal(expected, StatusFlags.ForBluetoothController(0x1, scanning, adapterError));

    [Theory]
    [InlineData(false, false, 0x1)]
    [InlineData(true, false, 0x3)]
    [InlineData(false, true, 0x10001)]
    [InlineData(true, true, 0x10003)]
    public void ThermoHygrometerController_bit1_受信中_bit16_生存中(bool receiving, bool alive, int expected)
        => Assert.Equal(expected, StatusFlags.ForThermoHygrometerController(0x1, receiving, alive));

    [Fact]
    public void 基底が立てた_bit1_は実際の状態で上書きし_他のビットは残す()
    {
        // bit1 is decided by the real state (scanning / receiving), whatever value comes in.
        Assert.Equal(0x1 | 0x4, StatusFlags.ForBluetoothController(0x1 | 0x2 | 0x4 | 0x10000, scanning: false, adapterError: false));
        Assert.Equal(0x1, StatusFlags.ForThermoHygrometerController(0x1 | 0x2 | 0x10000, receiving: false, alive: false));
    }

    [Fact]
    public void ビット値は公式の流儀() // bit0 Alive / bit1 Connected / 16.. provider specific
    {
        Assert.Equal(0x2, StatusFlags.Running);
        Assert.Equal(0x10000, StatusFlags.ProviderBit16);
    }
}

/// <summary>機能: Variable の値（設計書 4章・4.1。途絶中は null、単位は親 Controller の option）</summary>
public class MeterValuesTests
{
    private static readonly MacAddress Mac = MacAddress.Parse("C1:23:45:67:89:AB");
    private static readonly DateTime T0 = new(2026, 11, 25, 1, 2, 3, DateTimeKind.Utc);
    private static readonly DateTime TB = new(2026, 11, 25, 1, 0, 0, DateTimeKind.Utc);

    private static MeterSnapshot Alive(string? model = "Meter")
    {
        var d = Psychrometrics.Compute(13.1, 67)!.Value;
        return new MeterSnapshot(Mac, true, T0, 13.1, 67, d.DewPointC, d.SaturationDeficitGm3, d.SaturationDeficitKPa, d.AbsoluteHumidityGm3,
            -61, 96, TB, model, TB, 300, T0);
    }

    private static MeterSnapshot Stale()
        => new(Mac, false, T0, null, null, null, null, null, null, null, null, null, null, null, 300, T0.AddMinutes(10));

    private static readonly MeterUnits Celsius = new(TemperatureUnit.Celsius, SaturationDeficitUnit.GramsPerCubicMetre);
    private static readonly MeterUnits Fahrenheit = new(TemperatureUnit.Fahrenheit, SaturationDeficitUnit.KiloPascal);

    [Fact]
    public void 受信中の値_検算例_13_1度_67パーセント()
    {
        var s = Alive();
        Assert.Equal(13.1, (double?)MeterValues.Get(s, MeterValueKind.Temperature, Celsius));
        Assert.Equal(67.0, (double?)MeterValues.Get(s, MeterValueKind.Humidity, Celsius));
        Assert.Equal(7.1, (double)MeterValues.Get(s, MeterValueKind.DewPoint, Celsius)!, 1);
        Assert.Equal(7.65, (double)MeterValues.Get(s, MeterValueKind.AbsoluteHumidity, Celsius)!, 2);
        Assert.Equal(s.SaturationDeficitGm3, (double?)MeterValues.Get(s, MeterValueKind.SaturationDeficit, Celsius));
        Assert.Equal(-61, (int?)MeterValues.Get(s, MeterValueKind.Rssi, Celsius));
        Assert.Equal(T0, (DateTime?)MeterValues.Get(s, MeterValueKind.LastReceived, Celsius));
        Assert.Equal(true, MeterValues.Get(s, MeterValueKind.IsAlive, Celsius));
        Assert.Equal(96, (int?)MeterValues.Get(s, MeterValueKind.Battery, Celsius));
        Assert.Equal("Meter", MeterValues.Get(s, MeterValueKind.Model, Celsius));
    }

    [Fact]
    public void 華氏と_kPa_は温度系と飽差だけに効く()
    {
        var s = Alive();
        Assert.Equal(13.1 * 9 / 5 + 32, (double)MeterValues.Get(s, MeterValueKind.Temperature, Fahrenheit)!, 9);
        Assert.Equal(s.DewPointC!.Value * 9 / 5 + 32, (double)MeterValues.Get(s, MeterValueKind.DewPoint, Fahrenheit)!, 9);
        Assert.Equal(0.50, (double)MeterValues.Get(s, MeterValueKind.SaturationDeficit, Fahrenheit)!, 2);
        Assert.Equal(67.0, (double?)MeterValues.Get(s, MeterValueKind.Humidity, Fahrenheit));
        Assert.Equal(s.AbsoluteHumidityGm3, (double?)MeterValues.Get(s, MeterValueKind.AbsoluteHumidity, Fahrenheit)); // always g/m3
    }

    [Theory]
    [InlineData(MeterValueKind.Temperature)]
    [InlineData(MeterValueKind.Humidity)]
    [InlineData(MeterValueKind.DewPoint)]
    [InlineData(MeterValueKind.SaturationDeficit)]
    [InlineData(MeterValueKind.AbsoluteHumidity)]
    [InlineData(MeterValueKind.Rssi)]
    [InlineData(MeterValueKind.Battery)]
    [InlineData(MeterValueKind.Model)]
    public void 途絶中は_null(MeterValueKind kind) => Assert.Null(MeterValues.Get(Stale(), kind, Celsius));

    [Fact]
    public void 途絶中も_LastReceived_は最後の受信日時_IsAlive_は_false()
    {
        Assert.Equal(T0, (DateTime?)MeterValues.Get(Stale(), MeterValueKind.LastReceived, Celsius));
        Assert.Equal(false, MeterValues.Get(Stale(), MeterValueKind.IsAlive, Celsius));
    }

    [Fact]
    public void 日時は_UTC()
        => Assert.Equal(DateTimeKind.Utc, ((DateTime)MeterValues.Get(Alive(), MeterValueKind.LastReceived, Celsius)!).Kind);

    [Theory]
    [InlineData("Meter", "Meter")]
    [InlineData("IndoorOutdoorThermoHygrometer", "IndoorOutdoorThermoHygrometer")]
    [InlineData("MeterPlus", "MeterPlus")]
    [InlineData("MeterPro", "MeterPro")]
    [InlineData("MeterProCO2", "MeterProCO2")]
    [InlineData("Unknown(0x7A)", "Unknown")]
    [InlineData("Bot", "Unknown")]
    [InlineData(null, null)]
    public void 機種名は設計書の5種類と_Unknown(string? core, string? expected)
        => Assert.Equal(expected, ModelNames.ToProviderName(core));

    [Fact]
    public void Snapshot_は同一受信時点の組_キーは空白なし_Pascal()
    {
        var d = (IDictionary<string, object?>)MeterValues.Get(Alive(), MeterValueKind.Snapshot, Celsius)!;
        Assert.Equal(new[] { "IsAlive", "Time", "Temperature", "Humidity", "DewPoint", "SaturationDeficit", "Rssi", "Battery", "BatteryTime", "Model" }, d.Keys);
        Assert.Equal(true, d["IsAlive"]);
        Assert.Equal(T0, d["Time"]);
        Assert.Equal(13.1, d["Temperature"]);
        Assert.Equal(67.0, d["Humidity"]);
        Assert.IsType<double>(d["DewPoint"]);
        Assert.IsType<double>(d["SaturationDeficit"]);
        Assert.Equal(-61, d["Rssi"]);
        Assert.Equal(96, d["Battery"]);
        Assert.Equal(TB, d["BatteryTime"]);
        Assert.Equal("Meter", d["Model"]);
    }

    [Fact]
    public void Snapshot_途絶中は温湿度系が_null_Time_は最後の受信日時()
    {
        var d = (IDictionary<string, object?>)MeterValues.Get(Stale(), MeterValueKind.Snapshot, Celsius)!;
        Assert.Equal(false, d["IsAlive"]);
        Assert.Equal(T0, d["Time"]);
        foreach (var k in new[] { "Temperature", "Humidity", "DewPoint", "SaturationDeficit", "Rssi", "Battery", "BatteryTime", "Model" })
            Assert.Null(d[k]);
    }

    [Fact]
    public void Snapshot_に単位が効く()
    {
        var d = (IDictionary<string, object?>)MeterValues.Get(Alive(), MeterValueKind.Snapshot, Fahrenheit)!;
        Assert.Equal(13.1 * 9 / 5 + 32, (double)d["Temperature"]!, 9);
        Assert.Equal(0.50, (double)d["SaturationDeficit"]!, 2);
    }

    [Fact]
    public void 値の型は設計書の型()
    {
        var s = Alive();
        Assert.IsType<double>(MeterValues.Get(s, MeterValueKind.Temperature, Celsius));
        Assert.IsType<int>(MeterValues.Get(s, MeterValueKind.Rssi, Celsius));
        Assert.IsType<int>(MeterValues.Get(s, MeterValueKind.Battery, Celsius));
        Assert.IsType<DateTime>(MeterValues.Get(s, MeterValueKind.LastReceived, Celsius));
        Assert.IsType<bool>(MeterValues.Get(s, MeterValueKind.IsAlive, Celsius));
        Assert.IsType<string>(MeterValues.Get(s, MeterValueKind.Model, Celsius));
        Assert.IsType<Dictionary<string, object?>>(MeterValues.Get(s, MeterValueKind.Snapshot, Celsius));
    }
}

/// <summary>機能: Event の通知内容と一覧 Variable の要素（設計書 4章・5章。キーは空白なし Pascal、配列は object[]）</summary>
public class NotificationsTests
{
    private static readonly MacAddress Mac = MacAddress.Parse("C1:23:45:67:89:AB");
    private static readonly DateTime T0 = new(2026, 11, 25, 1, 2, 3, DateTimeKind.Utc);
    private static readonly MeterUnits Celsius = new(TemperatureUnit.Celsius, SaturationDeficitUnit.GramsPerCubicMetre);

    [Fact]
    public void MeasurementReceived()
    {
        var d = Psychrometrics.Compute(13.1, 67)!.Value;
        var n = Notifications.MeasurementReceived(new MeterReceivedEventArgs(Mac, T0, 13.1, 67, -61, d), Celsius);
        Assert.Equal(new[] { "Time", "Temperature", "Humidity", "DewPoint", "SaturationDeficit", "Rssi" }, n.Keys);
        Assert.Equal(T0, n["Time"]);
        Assert.Equal(13.1, n["Temperature"]);
        Assert.Equal(67.0, n["Humidity"]);
        Assert.Equal(d.DewPointC, n["DewPoint"]);
        Assert.Equal(d.SaturationDeficitGm3, n["SaturationDeficit"]);
        Assert.Equal(-61, n["Rssi"]);
    }

    [Fact]
    public void MeasurementReceived_華氏と_kPa()
    {
        var d = Psychrometrics.Compute(13.1, 67)!.Value;
        var n = Notifications.MeasurementReceived(new MeterReceivedEventArgs(Mac, T0, 13.1, 67, null, d),
            new MeterUnits(TemperatureUnit.Fahrenheit, SaturationDeficitUnit.KiloPascal));
        Assert.Equal(13.1 * 9 / 5 + 32, (double)n["Temperature"]!, 9);
        Assert.Equal(d.SaturationDeficitKPa, n["SaturationDeficit"]);
        Assert.Null(n["Rssi"]);
    }

    [Fact]
    public void AliveChanged()
    {
        var n = Notifications.AliveChanged(new MeterAliveChangedEventArgs(Mac, T0.AddMinutes(5), false, T0));
        Assert.Equal(new[] { "Time", "IsAlive", "LastReceived" }, n.Keys);
        Assert.Equal(T0.AddMinutes(5), n["Time"]);
        Assert.Equal(false, n["IsAlive"]);
        Assert.Equal(T0, n["LastReceived"]);
    }

    [Fact]
    public void UnknownDeviceDetected()
    {
        var n = Notifications.UnknownDeviceDetected(new DiscoveredMeter(Mac, null, -70, T0));
        Assert.Equal(new[] { "Time", "MacAddress", "Rssi", "Model" }, n.Keys);
        Assert.Equal(T0, n["Time"]);
        Assert.Equal("C1:23:45:67:89:AB", n["MacAddress"]);
        Assert.Equal(-70, n["Rssi"]);
        Assert.Null(n["Model"]);
    }

    [Fact]
    public void DiscoveredDevices_は_object配列()
    {
        var a = Notifications.DiscoveredDevices(new[]
        {
            new DiscoveredMeter(Mac, "Meter", -70, T0),
            new DiscoveredMeter(MacAddress.Parse("E4:56:78:9A:BC:DE"), "Unknown(0x7A)", null, T0),
        });
        Assert.IsType<object[]>(a);
        var e0 = Assert.IsType<Dictionary<string, object?>>(a[0]);
        Assert.Equal(new[] { "MacAddress", "Model", "Rssi", "LastReceived" }, e0.Keys);
        Assert.Equal("C1:23:45:67:89:AB", e0["MacAddress"]);
        Assert.Equal("Meter", e0["Model"]);
        Assert.Equal(-70, e0["Rssi"]);
        Assert.Equal(T0, e0["LastReceived"]);
        var e1 = (IDictionary<string, object?>)a[1];
        Assert.Equal("Unknown", e1["Model"]);
        Assert.Null(e1["Rssi"]);
    }

    [Fact]
    public void DeviceStatuses_は_object配列()
    {
        var alive = new MeterSnapshot(Mac, true, T0, 1, 50, 0, 0, 0, 0, -60, null, null, null, null, 300, T0);
        var a = Notifications.DeviceStatuses(new[] { alive });
        var e = Assert.IsType<Dictionary<string, object?>>(Assert.Single(a));
        Assert.Equal(new[] { "MacAddress", "IsAlive", "LastReceived", "Rssi" }, e.Keys);
        Assert.Equal("C1:23:45:67:89:AB", e["MacAddress"]);
        Assert.Equal(true, e["IsAlive"]);
        Assert.Equal(T0, e["LastReceived"]);
        Assert.Equal(-60, e["Rssi"]);
    }

    [Fact]
    public void 空の一覧も_object配列() => Assert.Empty(Assert.IsType<object[]>(Notifications.DeviceStatuses(Array.Empty<MeterSnapshot>())));
}
