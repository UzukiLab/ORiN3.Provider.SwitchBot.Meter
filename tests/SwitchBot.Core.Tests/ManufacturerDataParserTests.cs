namespace SwitchBot.Core.Tests;

/// <summary>機能: 製造者データ（会社ID 0x0969）の解読（仕様書 2.2、実機キャプチャ）</summary>
public class ManufacturerDataParserTests
{
    private static MeterManufacturerData ParseOk(string hexWithCompanyId)
    {
        var (company, payload) = Hex.SplitCompany(hexWithCompanyId);
        Assert.Equal(MeterAdvertisementParser.CompanyId, company);
        var result = MeterAdvertisementParser.ParseManufacturerData(payload, out var data);
        Assert.Equal(MeterDataError.None, result);
        Assert.NotNull(data);
        return data!;
    }

    [Fact]
    public void 実機_T_20_9度_48パーセント()
    {
        var d = ParseOk("6909c123456789ab2403099430");
        Assert.Equal(MacAddress.Parse("C1:23:45:67:89:AB"), d.EmbeddedMac);
        Assert.Equal(20.9, d.TemperatureC, 10);
        Assert.Equal(48, d.Humidity);
        Assert.False(d.FahrenheitDisplay);
        Assert.Equal(11, d.PayloadLength);
    }

    [Fact]
    public void 実機_T_22_3度_53パーセント()
    {
        var d = ParseOk("6909c123456789ab4803039635");
        Assert.Equal(22.3, d.TemperatureC, 10);
        Assert.Equal(53, d.Humidity);
    }

    [Fact]
    public void 実機_w_防水温湿度計_12_6度_75パーセント_長さ12()
    {
        var d = ParseOk("6909e456789abcde5c0a068c4b00");
        Assert.Equal(MacAddress.Parse("E4:56:78:9A:BC:DE"), d.EmbeddedMac);
        Assert.Equal(12.6, d.TemperatureC, 10);
        Assert.Equal(75, d.Humidity);
        Assert.Equal(12, d.PayloadLength);
    }

    [Fact]
    public void 合成_符号ビット0は負の温度_マイナス12_6度()
    {
        // SYNTHETIC: real 'w' capture with byte9 bit7 cleared (0x8c -> 0x0c). Negative temperatures are
        // not yet verified on hardware (仕様書 9.1).
        var d = ParseOk("6909e456789abcde5c0a060c4b00");
        Assert.Equal(-12.6, d.TemperatureC, 10);
        Assert.Equal(75, d.Humidity);
    }

    [Fact]
    public void 合成_マイナス0_5度()
    {
        // SYNTHETIC: byte8 = 0x05 (0.5), byte9 = 0x00 (sign 0 = negative, integer 0), humidity 90 %.
        var d = ParseOk("6909c123456789ab240305005a");
        Assert.Equal(-0.5, d.TemperatureC, 10);
        Assert.Equal(90, d.Humidity);
    }

    [Fact]
    public void 合成_byte8の上位4bitは温度に影響しない()
    {
        // SYNTHETIC: byte8 = 0xF9 -> only the low nibble (9) is the decimal digit.
        var d = ParseOk("6909c123456789ab24 03 f9 94 30".Replace(" ", ""));
        Assert.Equal(20.9, d.TemperatureC, 10);
    }

    [Fact]
    public void 合成_華氏表示フラグは湿度から除き_温度は摂氏のまま()
    {
        // SYNTHETIC: byte10 = 0xB0 (bit7 = °F display flag, humidity 48). The transmitted value being
        // Celsius regardless of the display unit is documented but UNVERIFIED on hardware (仕様書 9.1).
        var d = ParseOk("69 09 c123456789ab 24 03 09 94 b0".Replace(" ", ""));
        Assert.True(d.FahrenheitDisplay);
        Assert.Equal(48, d.Humidity);
        Assert.Equal(20.9, d.TemperatureC, 10);
    }

    [Fact]
    public void 生データを保持する()
    {
        var (_, payload) = Hex.SplitCompany("6909c123456789ab2403099430");
        MeterAdvertisementParser.ParseManufacturerData(payload, out var d);
        Assert.Equal(payload, d!.Raw);
    }
}

/// <summary>機能: 無効値の判定（review S4 / 仕様書 2.3）。無効な受信は Received を出さず捨てる。</summary>
public class ValidityRuleTests
{
    private static MeterDataError Parse(string payloadHex) => MeterAdvertisementParser.ParseManufacturerData(Hex.Bytes(payloadHex), out _);

    [Theory]
    [InlineData("")]
    [InlineData("c123456789ab")]
    [InlineData("c123456789ab24030994")] // 10 bytes
    public void 短すぎるデータは無効(string payload) => Assert.Equal(MeterDataError.TooShort, Parse(payload));

    [Fact]
    public void 温度0かつ湿度0は無効() => Assert.Equal(MeterDataError.AllZero, Parse("c123456789ab240300 80 00"));

    [Fact]
    public void 湿度0は無効_露点が計算できないため() => Assert.Equal(MeterDataError.HumidityZero, Parse("c123456789ab240309 94 00"));

    [Fact]
    public void 華氏フラグ付きでも湿度0は無効() => Assert.Equal(MeterDataError.HumidityZero, Parse("c123456789ab240309 94 80"));

    [Theory]
    [InlineData("65")] // 101
    [InlineData("7f")] // 127
    [InlineData("e5")] // F flag + 101
    public void 湿度100超は無効(string b10) => Assert.Equal(MeterDataError.HumidityOutOfRange, Parse("c123456789ab240309 94" + b10));

    [Fact]
    public void 湿度100は有効()
    {
        Assert.Equal(MeterDataError.None, Parse("c123456789ab240309 94 64"));
    }

    [Fact]
    public void 小数桁が9を超えるものは無効() => Assert.Equal(MeterDataError.TemperatureDecimalOutOfRange, Parse("c123456789ab240 30a 94 30".Replace(" ", "")));

    [Fact]
    public void 無効時は出力がnull()
    {
        MeterAdvertisementParser.ParseManufacturerData(Hex.Bytes("c1234567"), out var d);
        Assert.Null(d);
    }
}

/// <summary>機能: サービスデータ（UUID 0xFD3D、スキャン応答）の解読と機種名の対応（仕様書 2.3/2.4、review D7）</summary>
public class ServiceDataParserTests
{
    [Fact]
    public void 実機_T_機種Meter_電池100()
    {
        Assert.True(MeterAdvertisementParser.TryParseServiceData(Hex.Bytes("540064099430"), out var s));
        Assert.Equal(0x54, s!.ModelByte);
        Assert.Equal("Meter", s.ModelName);
        Assert.True(s.IsMeter);
        Assert.Equal(100, s.BatteryPercent);
        Assert.False(s.Bit7Flag);
    }

    [Theory]
    [InlineData("778060")]
    [InlineData("77c060")]
    public void 実機_w_機種IndoorOutdoorThermoHygrometer_電池96(string hex)
    {
        Assert.True(MeterAdvertisementParser.TryParseServiceData(Hex.Bytes(hex), out var s));
        Assert.Equal("IndoorOutdoorThermoHygrometer", s!.ModelName);
        Assert.True(s.IsMeter);
        Assert.Equal(96, s.BatteryPercent);
    }

    [Fact]
    public void 合成_機種バイトと電池はbit7を落として読む()
    {
        // SYNTHETIC: model 0xD4 (bit7 set -> 'T'), battery 0xE4 (bit7 set -> 100).
        Assert.True(MeterAdvertisementParser.TryParseServiceData(Hex.Bytes("d400e4"), out var s));
        Assert.Equal(0x54, s!.ModelByte);
        Assert.True(s.Bit7Flag);
        Assert.Equal("Meter", s.ModelName);
        Assert.Equal(100, s.BatteryPercent);
    }

    [Fact]
    public void 電池バイトが無いときは電池null_機種は取れる()
    {
        Assert.True(MeterAdvertisementParser.TryParseServiceData(Hex.Bytes("7780"), out var s));
        Assert.Equal("IndoorOutdoorThermoHygrometer", s!.ModelName);
        Assert.Null(s.BatteryPercent);
    }

    [Fact]
    public void 合成_電池が100超はnull()
    {
        Assert.True(MeterAdvertisementParser.TryParseServiceData(Hex.Bytes("540065"), out var s));
        Assert.Null(s!.BatteryPercent);
    }

    [Fact]
    public void 空のサービスデータは解読しない()
    {
        Assert.False(MeterAdvertisementParser.TryParseServiceData(ReadOnlySpan<byte>.Empty, out var s));
        Assert.Null(s);
    }

    [Theory]
    [InlineData(0x54, "Meter")]               // 'T'
    [InlineData(0x74, "Meter")]               // 't' (pySwitchbot, unverified)
    [InlineData(0x69, "MeterPlus")]           // 'i'
    [InlineData(0x49, "MeterPlus")]           // 'I'
    [InlineData(0x77, "IndoorOutdoorThermoHygrometer")]  // 'w'
    [InlineData(0x57, "IndoorOutdoorThermoHygrometer")]  // 'W'
    [InlineData(0x34, "MeterPro")]            // '4'
    [InlineData(0x14, "MeterPro")]            // 0x14 (pySwitchbot b"\x14")
    [InlineData(0x35, "MeterProCO2")]         // '5'
    [InlineData(0x15, "MeterProCO2")]         // 0x15
    public void 温湿度計の機種名(byte model, string name)
    {
        Assert.Equal(name, MeterModels.GetName(model));
        Assert.True(MeterModels.IsMeter(model));
    }

    [Theory]
    [InlineData(0x48, "Bot")]       // 'H'
    [InlineData(0x63, "Curtain")]   // 'c'
    [InlineData(0x64, "ContactSensor")] // 'd'
    [InlineData(0x76, "Hub2")]      // 'v'
    public void 温湿度計以外の既知機種は非メーター(byte model, string name)
    {
        Assert.Equal(name, MeterModels.GetName(model));
        Assert.False(MeterModels.IsMeter(model));
        Assert.True(MeterModels.IsKnown(model));
    }

    [Theory]
    [InlineData(0x01, "Unknown(0x01)")]
    [InlineData(0x7E, "Unknown(0x7E)")]
    public void 未知の機種はUnknown表記(byte model, string name)
    {
        Assert.Equal(name, MeterModels.GetName(model));
        Assert.False(MeterModels.IsMeter(model));
        Assert.False(MeterModels.IsKnown(model));
    }

    [Fact]
    public void 機種名はbit7を落として判定する()
    {
        Assert.Equal("IndoorOutdoorThermoHygrometer", MeterModels.GetName(0xF7));
    }

    [Theory]
    [InlineData(11, true)]
    [InlineData(12, true)]
    [InlineData(10, false)]
    [InlineData(13, false)]
    public void サービスデータ未取得時の温湿度計推定は製造者データ長11か12(int payloadLength, bool expected)
    {
        Assert.Equal(expected, MeterModels.LooksLikeMeterPayload(payloadLength));
    }

    [Fact]
    public void サービスUUIDは0xFD3Dと旧0x0D00()
    {
        Assert.Equal(new Guid("0000fd3d-0000-1000-8000-00805f9b34fb"), MeterAdvertisementParser.ServiceUuid);
        Assert.Equal(new Guid("00000d00-0000-1000-8000-00805f9b34fb"), MeterAdvertisementParser.LegacyServiceUuid);
    }
}
