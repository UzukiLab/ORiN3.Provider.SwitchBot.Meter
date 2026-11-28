namespace SwitchBot.Core.Tests;

/// <summary>機能: 派生値（Tetens式、設計書 6章）。プロバイダーでは丸めない（review D18）。</summary>
public class PsychrometricsTests
{
    [Fact]
    public void 検算例_13_1度_67パーセント_アプリ表示と一致()
    {
        var d = Psychrometrics.Compute(13.1, 67)!.Value;
        Assert.Equal(7.65, Math.Round(d.AbsoluteHumidityGm3, 2));
        Assert.Equal(7.1, Math.Round(d.DewPointC, 1));
        Assert.Equal(0.50, Math.Round(d.SaturationDeficitKPa, 2));
    }

    [Fact]
    public void 検算例_13_1度_67パーセント_飽差gm3は約3_77()
    {
        // review M2: hand calculation es=1.508 kPa, ea=1.010 kPa -> 3.77 g/m3 (not compared with the app).
        var d = Psychrometrics.Compute(13.1, 67)!.Value;
        Assert.Equal(3.77, Math.Round(d.SaturationDeficitGm3, 2));
    }

    [Fact]
    public void 丸めずに全精度で返す()
    {
        var d = Psychrometrics.Compute(13.1, 67)!.Value;
        Assert.Equal(1.5075965448, d.SaturationVaporPressureKPa, 1e-9);
        Assert.Equal(1.010089685, d.VaporPressureKPa, 1e-9);
        Assert.Equal(0.4975068598, d.SaturationDeficitKPa, 1e-9);
        Assert.Equal(3.7662790048, d.SaturationDeficitGm3, 1e-9);
        Assert.Equal(7.6466876764, d.AbsoluteHumidityGm3, 1e-9);
        Assert.Equal(7.1192204225, d.DewPointC, 1e-9);
    }

    [Fact]
    public void 実機値_20_9度_48パーセント()
    {
        var d = Psychrometrics.Compute(20.9, 48)!.Value;
        Assert.Equal(9.4878428106, d.DewPointC, 1e-9);
        Assert.Equal(9.4721624114, d.SaturationDeficitGm3, 1e-9);
    }

    [Fact]
    public void 湿度100パーセントでは露点は気温と等しく飽差は0()
    {
        var d = Psychrometrics.Compute(30, 100)!.Value;
        Assert.Equal(30.0, d.DewPointC, 1e-9);
        Assert.Equal(0.0, d.SaturationDeficitKPa, 1e-12);
        Assert.Equal(0.0, d.SaturationDeficitGm3, 1e-12);
    }

    [Fact]
    public void 氷点下でも水面上のTetens式で計算する()
    {
        var d = Psychrometrics.Compute(-5, 80)!.Value;
        Assert.Equal(-7.9015756972, d.DewPointC, 1e-9);
        Assert.Equal(2.7229221204, d.AbsoluteHumidityGm3, 1e-9);
    }

    [Theory]
    [InlineData(20.0, 0.0)]
    [InlineData(20.0, -1.0)]
    [InlineData(20.0, 100.5)]
    [InlineData(double.NaN, 50.0)]
    [InlineData(20.0, double.PositiveInfinity)]
    public void 計算できない入力はnull(double t, double rh)
    {
        Assert.Null(Psychrometrics.Compute(t, rh));
    }

    [Theory]
    [InlineData(20.9, 69.62)]
    [InlineData(-40.0, -40.0)]
    [InlineData(0.0, 32.0)]
    [InlineData(100.0, 212.0)]
    public void 摂氏から華氏(double c, double f)
    {
        Assert.Equal(f, Psychrometrics.CelsiusToFahrenheit(c), 1e-9);
    }
}

/// <summary>機能: 単位オプション（設計書 v0.6 3.2: Temperature Unit "Celsius"/"Fahrenheit"、Saturation Deficit Unit "g/m3"/"kPa"）</summary>
public class UnitOptionTests
{
    [Theory]
    [InlineData("Celsius", TemperatureUnit.Celsius)]
    [InlineData("Fahrenheit", TemperatureUnit.Fahrenheit)]
    public void 温度単位の文字列(string text, TemperatureUnit unit)
    {
        Assert.True(Units.TryParseTemperatureUnit(text, out var u));
        Assert.Equal(unit, u);
        Assert.Equal(text, Units.ToOptionString(unit));
    }

    [Theory]
    [InlineData("g/m3", SaturationDeficitUnit.GramsPerCubicMetre)]
    [InlineData("kPa", SaturationDeficitUnit.KiloPascal)]
    public void 飽差単位の文字列(string text, SaturationDeficitUnit unit)
    {
        Assert.True(Units.TryParseSaturationDeficitUnit(text, out var u));
        Assert.Equal(unit, u);
        Assert.Equal(text, Units.ToOptionString(unit));
    }

    [Theory]
    [InlineData("C")]
    [InlineData("F")]
    [InlineData("celsius")]
    [InlineData("FAHRENHEIT")]
    [InlineData("K")]
    [InlineData("")]
    [InlineData(null)]
    public void 不正な温度単位は拒否_大文字小文字は区別(string? text) => Assert.False(Units.TryParseTemperatureUnit(text, out _));

    [Theory]
    [InlineData("g/m³")]
    [InlineData("KPA")]
    [InlineData(null)]
    public void 不正な飽差単位は拒否(string? text) => Assert.False(Units.TryParseSaturationDeficitUnit(text, out _));

    [Fact]
    public void 温度の換算は計算後に行う()
    {
        Assert.Equal(69.62, Units.Convert(20.9, TemperatureUnit.Fahrenheit), 1e-9);
        Assert.Equal(20.9, Units.Convert(20.9, TemperatureUnit.Celsius), 1e-12);
        Assert.Null(Units.Convert((double?)null, TemperatureUnit.Fahrenheit));
    }

    [Fact]
    public void 飽差は単位で選ぶ()
    {
        var d = Psychrometrics.Compute(13.1, 67)!.Value;
        Assert.Equal(d.SaturationDeficitGm3, Units.SaturationDeficit(d, SaturationDeficitUnit.GramsPerCubicMetre));
        Assert.Equal(d.SaturationDeficitKPa, Units.SaturationDeficit(d, SaturationDeficitUnit.KiloPascal));
    }
}
