namespace SwitchBot.Core.Tests;

/// <summary>機能: 受信の振り分けと Received イベント（設計書 3.1 / 5.1、review D9/D15）</summary>
public class MeterReceptionTests
{
    private static RegistryFixture Registered()
    {
        var f = new RegistryFixture();
        f.Registry.Register(TestPackets.T1);
        return f;
    }

    [Fact]
    public void 受信で温湿度と派生値とRSSIとLastReceivedが更新される()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.RawMfg(TestPackets.T1, Hex.SplitCompany("6909c123456789ab2403099430").Payload, rssi: -71));
        var s = f.Registry.GetSnapshot(TestPackets.T1);
        Assert.True(s.IsAlive);
        Assert.Equal(20.9, s.TemperatureC);
        Assert.Equal(48.0, s.Humidity);
        Assert.Equal(-71, s.Rssi);
        Assert.Equal(f.Now, s.LastReceivedUtc);
        var d = Psychrometrics.Compute(20.9, 48)!.Value;
        Assert.Equal(d.DewPointC, s.DewPointC);
        Assert.Equal(d.SaturationDeficitGm3, s.SaturationDeficitGm3);
        Assert.Equal(d.SaturationDeficitKPa, s.SaturationDeficitKPa);
        Assert.Equal(d.AbsoluteHumidityGm3, s.AbsoluteHumidityGm3);
    }

    [Fact]
    public void 日時はすべてUTC()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.Combined(TestPackets.T1, 20.9, 48, "540064"));
        var s = f.Registry.GetSnapshot(TestPackets.T1);
        Assert.Equal(DateTimeKind.Utc, s.LastReceivedUtc!.Value.Kind);
        Assert.Equal(DateTimeKind.Utc, s.BatteryTimeUtc!.Value.Kind);
        Assert.Equal(DateTimeKind.Utc, s.SnapshotTimeUtc.Kind);
        Assert.Equal(DateTimeKind.Utc, f.Received[0].TimeUtc.Kind);
        Assert.Equal(DateTimeKind.Utc, f.AliveChanged[0].TimeUtc.Kind);
    }

    [Fact]
    public void Receivedは受信ごとに1回_内容は同じ受信の値()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 20.9, 48, rssi: -50));
        f.Clock.AdvanceSeconds(2);
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 21.0, 47, rssi: -52));
        Assert.Equal(2, f.Received.Count);
        var e = f.Received[1];
        Assert.Equal(TestPackets.T1, e.Mac);
        Assert.Equal(f.Now, e.TimeUtc);
        Assert.Equal(21.0, e.TemperatureC);
        Assert.Equal(47.0, e.Humidity);
        Assert.Equal(-52, e.Rssi);
        Assert.Equal(Psychrometrics.Compute(21.0, 47)!.Value, e.Derived);
    }

    [Fact]
    public void 無効な受信は捨てて前回の値を保つ()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 20.9, 48));
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 20.9, 101));
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 0, 0));
        Assert.Single(f.Received);
        Assert.Equal(48.0, f.Registry.GetSnapshot(TestPackets.T1).Humidity);
        Assert.Equal(new MeterDataError?[] { MeterDataError.HumidityOutOfRange, MeterDataError.AllZero },
            f.Observed.Skip(1).Select(o => o.ManufacturerError).ToArray());
    }

    [Fact]
    public void 製造者データ内のMACが送信元と違う受信は捨てる()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 20.9, 48, embedded: TestPackets.X1));
        Assert.Empty(f.Received);
        Assert.False(f.Registry.GetSnapshot(TestPackets.T1).IsAlive);
        Assert.Equal(RejectReason.EmbeddedMacMismatch, Assert.Single(f.Observed).Reject);
    }

    [Fact]
    public void 会社IDが違う製造者データは無視する()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.RawMfg(TestPackets.T1, TestPackets.MfgPayload(TestPackets.T1, 20.9, 48), company: 0x004C));
        Assert.Empty(f.Received);
        Assert.Empty(f.Observed);
    }

    [Fact]
    public void RSSIが無い受信ではRssiはnull()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 20.9, 48, rssi: null));
        Assert.Null(f.Registry.GetSnapshot(TestPackets.T1).Rssi);
        Assert.Null(f.Received[0].Rssi);
    }

    [Fact]
    public void 既知の非メーター機種として登録されている機器の製造者データは読まない()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.ScanResponse(TestPackets.T1, "480064")); // 'H' = Bot
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 20.9, 48));
        Assert.Empty(f.Received);
        Assert.Equal(RejectReason.NotAMeter, f.Observed.Last().Reject);
    }

    [Fact]
    public void 観測イベントはSwitchBotの受信すべてに出る_登録有無とスキャン応答を区別()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 20.9, 48));
        f.Registry.Process(TestPackets.ScanResponse(TestPackets.T1, "540064099430"));
        f.Registry.Process(TestPackets.Adv(TestPackets.W1, 12.6, 75, length: 12));
        Assert.Equal(3, f.Observed.Count);
        Assert.True(f.Observed[0].IsRegistered);
        Assert.NotNull(f.Observed[0].Reading);
        Assert.True(f.Observed[1].IsScanResponse);
        Assert.Equal("Meter", f.Observed[1].Service!.ModelName);
        Assert.False(f.Observed[2].IsRegistered);
        Assert.Equal(RejectReason.None, f.Observed[2].Reject);
    }
}

/// <summary>機能: Windows の ADV / SCAN_RSP（別々の受信）を MAC で突き合わせる（設計書 7章、review D9）</summary>
public class ScanResponseMergeTests
{
    private static RegistryFixture Registered()
    {
        var f = new RegistryFixture();
        f.Registry.Register(TestPackets.T1);
        return f;
    }

    [Fact]
    public void スキャン応答で電池と機種と取得時刻が更新される()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 20.9, 48));
        f.Clock.AdvanceSeconds(1);
        f.Registry.Process(TestPackets.ScanResponse(TestPackets.T1, "540064099430"));
        var s = f.Registry.GetSnapshot(TestPackets.T1);
        Assert.Equal(100, s.Battery);
        Assert.Equal("Meter", s.Model);
        Assert.Equal(f.Now, s.BatteryTimeUtc);
        Assert.Equal(f.Now, s.ModelTimeUtc);
        Assert.Equal(f.Now.AddSeconds(-1), s.LastReceivedUtc);
    }

    [Fact]
    public void スキャン応答だけではReceivedを出さず生存にもしない()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.ScanResponse(TestPackets.T1, "540064099430"));
        Assert.Empty(f.Received);
        Assert.Empty(f.AliveChanged);
        var s = f.Registry.GetSnapshot(TestPackets.T1);
        Assert.False(s.IsAlive);
        Assert.Null(s.LastReceivedUtc);
    }

    [Fact]
    public void Tのサービスデータの温湿度は使わない()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.ScanResponse(TestPackets.T1, "540064099430"));
        Assert.Null(f.Registry.GetSnapshot(TestPackets.T1).TemperatureC);
    }

    [Fact]
    public void スキャン応答のRSSIはRssiに反映しない()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 20.9, 48, rssi: -55));
        f.Registry.Process(TestPackets.ScanResponse(TestPackets.T1, "540064", rssi: -90));
        Assert.Equal(-55, f.Registry.GetSnapshot(TestPackets.T1).Rssi);
    }

    [Fact]
    public void スキャン応答が先に届いても両方反映される()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.ScanResponse(TestPackets.T1, "540050"));
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 20.9, 48));
        var s = f.Registry.GetSnapshot(TestPackets.T1);
        Assert.True(s.IsAlive);
        Assert.Equal(80, s.Battery);
        Assert.Equal("Meter", s.Model);
    }

    [Fact]
    public void BlueZ形式で1回の受信に両方あればReceived1回と電池更新()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.Combined(TestPackets.T1, 20.9, 48, "540064099430"));
        Assert.Single(f.Received);
        var s = f.Registry.GetSnapshot(TestPackets.T1);
        Assert.Equal(100, s.Battery);
        Assert.Equal(20.9, s.TemperatureC);
    }

    [Fact]
    public void 電池が範囲外のスキャン応答では電池は前回値_機種は更新()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 20.9, 48));
        f.Registry.Process(TestPackets.ScanResponse(TestPackets.T1, "540050"));
        var batteryTime = f.Registry.GetSnapshot(TestPackets.T1).BatteryTimeUtc;
        f.Clock.AdvanceSeconds(5);
        f.Registry.Process(TestPackets.ScanResponse(TestPackets.T1, "54007f"));
        var s = f.Registry.GetSnapshot(TestPackets.T1);
        Assert.Equal(80, s.Battery);
        Assert.Equal(batteryTime, s.BatteryTimeUtc);
        Assert.Equal(f.Now, s.ModelTimeUtc);
    }

    [Fact]
    public void 旧UUID0x0D00のサービスデータも扱う()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 20.9, 48));
        f.Registry.Process(new SwitchBot.Ble.BleAdvertisement
        {
            Address = TestPackets.T1.Value,
            IsScanResponse = true,
            ServiceData = new Dictionary<Guid, byte[]> { [MeterAdvertisementParser.LegacyServiceUuid] = Hex.Bytes("54005a") },
        });
        Assert.Equal(90, f.Registry.GetSnapshot(TestPackets.T1).Battery);
    }
}
