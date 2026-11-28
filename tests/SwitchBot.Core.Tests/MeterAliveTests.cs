namespace SwitchBot.Core.Tests;

/// <summary>機能: 初期状態と途絶・復帰（設計書 4.1 / 5.2、review D3/D10/D11）。フェイク時計で検証。</summary>
public class MeterAliveTests
{
    private static RegistryFixture Registered(int stale = 300)
    {
        var f = new RegistryFixture();
        f.Registry.Register(TestPackets.W1, stale);
        return f;
    }

    [Fact]
    public void 登録直後はIsAlive偽で値もLastReceivedもnull()
    {
        var f = Registered();
        var s = f.Registry.GetSnapshot(TestPackets.W1);
        Assert.False(s.IsAlive);
        Assert.Null(s.LastReceivedUtc);
        Assert.Null(s.TemperatureC);
        Assert.Null(s.Humidity);
        Assert.Null(s.DewPointC);
        Assert.Null(s.SaturationDeficitGm3);
        Assert.Null(s.SaturationDeficitKPa);
        Assert.Null(s.AbsoluteHumidityGm3);
        Assert.Null(s.Rssi);
        Assert.Null(s.Battery);
        Assert.Null(s.BatteryTimeUtc);
        Assert.Null(s.Model);
        Assert.Null(s.ModelTimeUtc);
    }

    [Fact]
    public void 一度も受信しない間はAliveChangedを出さない()
    {
        var f = Registered();
        for (int i = 0; i < 5; i++) { f.Clock.AdvanceSeconds(300); f.Registry.Tick(); }
        Assert.Empty(f.AliveChanged);
    }

    [Fact]
    public void 最初の受信でAliveChanged真と短時間アクティブスキャン要求()
    {
        var f = Registered();
        f.Clock.AdvanceSeconds(5);
        f.Registry.Process(TestPackets.Adv(TestPackets.W1, 12.6, 75));
        var e = Assert.Single(f.AliveChanged);
        Assert.True(e.IsAlive);
        Assert.Equal(TestPackets.W1, e.Mac);
        Assert.Equal(f.Now, e.TimeUtc);
        Assert.Equal(f.Now, e.LastReceivedUtc);
        var r = Assert.Single(f.ScanRequests);
        Assert.Equal(ActiveScanRequestReason.FirstReception, r.Reason);
    }

    [Fact]
    public void StaleTimeoutSec未満は受信中のまま()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.Adv(TestPackets.W1, 12.6, 75));
        f.Clock.AdvanceSeconds(299.9);
        f.Registry.Tick();
        Assert.True(f.Registry.GetSnapshot(TestPackets.W1).IsAlive);
        Assert.Single(f.AliveChanged);
    }

    [Fact]
    public void StaleTimeoutSec経過で途絶しAliveChanged偽を判定時刻で1回だけ出す()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.Adv(TestPackets.W1, 12.6, 75));
        var received = f.Now;
        f.Clock.AdvanceSeconds(300.5);
        f.Registry.Tick();
        f.Clock.AdvanceSeconds(1);
        f.Registry.Tick();
        f.Clock.AdvanceSeconds(1000);
        f.Registry.Tick();
        Assert.Equal(2, f.AliveChanged.Count);
        var e = f.AliveChanged[1];
        Assert.False(e.IsAlive);
        Assert.Equal(received.AddSeconds(300.5), e.TimeUtc);
        Assert.Equal(received, e.LastReceivedUtc);
    }

    [Fact]
    public void 途絶中は温湿度系とRSSIと電池と機種がnullでLastReceivedは残る()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.ScanResponse(TestPackets.W1, "778060"));
        f.Registry.Process(TestPackets.Adv(TestPackets.W1, 12.6, 75));
        var received = f.Now;
        f.Clock.AdvanceSeconds(301);
        f.Registry.Tick();
        var s = f.Registry.GetSnapshot(TestPackets.W1);
        Assert.False(s.IsAlive);
        Assert.Equal(received, s.LastReceivedUtc);
        Assert.Null(s.TemperatureC);
        Assert.Null(s.Humidity);
        Assert.Null(s.DewPointC);
        Assert.Null(s.SaturationDeficitGm3);
        Assert.Null(s.SaturationDeficitKPa);
        Assert.Null(s.AbsoluteHumidityGm3);
        Assert.Null(s.Rssi);
        Assert.Null(s.Battery);
        Assert.Null(s.BatteryTimeUtc);
        Assert.Null(s.Model);
        Assert.Null(s.ModelTimeUtc);
    }

    [Fact]
    public void 復帰でAliveChanged真と復帰理由のアクティブスキャン要求()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.Adv(TestPackets.W1, 12.6, 75));
        f.Clock.AdvanceSeconds(400);
        f.Registry.Tick();
        f.Registry.Process(TestPackets.Adv(TestPackets.W1, 11.0, 80));
        Assert.Equal(new[] { true, false, true }, f.AliveChanged.Select(a => a.IsAlive).ToArray());
        Assert.Equal(new[] { ActiveScanRequestReason.FirstReception, ActiveScanRequestReason.Recovered }, f.ScanRequests.Select(r => r.Reason).ToArray());
        var s = f.Registry.GetSnapshot(TestPackets.W1);
        Assert.True(s.IsAlive);
        Assert.Equal(11.0, s.TemperatureC);
    }

    [Fact]
    public void 復帰しても電池と機種は次のスキャン応答までnull()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.ScanResponse(TestPackets.W1, "778060"));
        f.Registry.Process(TestPackets.Adv(TestPackets.W1, 12.6, 75));
        f.Clock.AdvanceSeconds(400);
        f.Registry.Tick();
        f.Registry.Process(TestPackets.Adv(TestPackets.W1, 12.6, 75));
        var s = f.Registry.GetSnapshot(TestPackets.W1);
        Assert.True(s.IsAlive);
        Assert.Null(s.Battery);
        Assert.Null(s.Model);
        f.Registry.Process(TestPackets.ScanResponse(TestPackets.W1, "77c05a"));
        s = f.Registry.GetSnapshot(TestPackets.W1);
        Assert.Equal(90, s.Battery);
        Assert.Equal("IndoorOutdoorThermoHygrometer", s.Model);
    }

    [Fact]
    public void 途絶判定はモノトニック時計で行い壁時計の補正では途絶しない()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.Adv(TestPackets.W1, 12.6, 75));
        f.Clock.JumpWallClock(TimeSpan.FromHours(1));
        f.Registry.Tick();
        Assert.True(f.Registry.GetSnapshot(TestPackets.W1).IsAlive);
    }

    [Fact]
    public void Tickを呼ばなくても読み出し時に途絶を反映しイベントも出す()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.Adv(TestPackets.W1, 12.6, 75));
        f.Clock.AdvanceSeconds(301);
        Assert.False(f.Registry.GetSnapshot(TestPackets.W1).IsAlive);
        Assert.False(f.AliveChanged.Last().IsAlive);
    }

    [Fact]
    public void 機器ごとのStaleTimeoutSecで判定する()
    {
        var f = new RegistryFixture();
        f.Registry.Register(TestPackets.W1, 10);
        f.Registry.Register(TestPackets.T1, 300);
        f.Registry.Process(TestPackets.Adv(TestPackets.W1, 12.6, 75, length: 12));
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 20.9, 48));
        f.Clock.AdvanceSeconds(11);
        f.Registry.Tick();
        Assert.False(f.Registry.GetSnapshot(TestPackets.W1).IsAlive);
        Assert.True(f.Registry.GetSnapshot(TestPackets.T1).IsAlive);
    }

    [Fact]
    public void 無効な受信は途絶からの復帰にならない()
    {
        var f = Registered();
        f.Registry.Process(TestPackets.Adv(TestPackets.W1, 12.6, 75));
        f.Clock.AdvanceSeconds(301);
        f.Registry.Tick();
        f.Registry.Process(TestPackets.Adv(TestPackets.W1, 12.6, 0)); // humidity 0 -> invalid
        Assert.False(f.Registry.GetSnapshot(TestPackets.W1).IsAlive);
    }

    [Fact]
    public void スキャン停止時は全台を即座に途絶扱いにする()
    {
        var f = new RegistryFixture();
        f.Registry.Register(TestPackets.W1);
        f.Registry.Register(TestPackets.T1);
        f.Registry.Process(TestPackets.Adv(TestPackets.W1, 12.6, 75));
        f.AliveChanged.Clear();
        f.Registry.MarkAllNotAlive();
        var e = Assert.Single(f.AliveChanged);  // T1 was never alive: no event
        Assert.Equal(TestPackets.W1, e.Mac);
        Assert.False(e.IsAlive);
        Assert.False(f.Registry.GetSnapshot(TestPackets.W1).IsAlive);
        Assert.NotNull(f.Registry.GetSnapshot(TestPackets.W1).LastReceivedUtc);
    }
}
