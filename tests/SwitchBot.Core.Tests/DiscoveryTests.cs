namespace SwitchBot.Core.Tests;

/// <summary>機能: 未登録機器の一覧 DiscoveredDevices（設計書 4章、review D7/D13）</summary>
public class DiscoveryTests
{
    [Fact]
    public void 未登録の温湿度計は発見リストに入る_機種はスキャン応答までnull()
    {
        var f = new RegistryFixture();
        f.Registry.Process(TestPackets.Adv(TestPackets.W1, 12.6, 75, rssi: -66, length: 12));
        var d = Assert.Single(f.Registry.GetDiscoveredMeters());
        Assert.Equal(TestPackets.W1, d.Mac);
        Assert.Null(d.Model);
        Assert.Equal(-66, d.Rssi);
        Assert.Equal(f.Now, d.LastReceivedUtc);
        Assert.Equal(DiscoveryChangeKind.Added, Assert.Single(f.Discovery).Kind);
    }

    [Fact]
    public void RSSIや時刻の更新だけではイベントを出さず値は更新する()
    {
        var f = new RegistryFixture();
        f.Registry.Process(TestPackets.Adv(TestPackets.W1, 12.6, 75, rssi: -66, length: 12));
        f.Clock.AdvanceSeconds(2);
        f.Registry.Process(TestPackets.Adv(TestPackets.W1, 12.6, 75, rssi: -60, length: 12));
        Assert.Single(f.Discovery);
        var d = Assert.Single(f.Registry.GetDiscoveredMeters());
        Assert.Equal(-60, d.Rssi);
        Assert.Equal(f.Now, d.LastReceivedUtc);
    }

    [Fact]
    public void スキャン応答で機種が埋まりUpdatedを出す()
    {
        var f = new RegistryFixture();
        f.Registry.Process(TestPackets.Adv(TestPackets.W1, 12.6, 75, length: 12));
        f.Registry.Process(TestPackets.ScanResponse(TestPackets.W1, "778060"));
        Assert.Equal("IndoorOutdoorThermoHygrometer", Assert.Single(f.Registry.GetDiscoveredMeters()).Model);
        Assert.Equal(DiscoveryChangeKind.Updated, f.Discovery.Last().Kind);
    }

    [Fact]
    public void 先に届いたスキャン応答の機種も使う()
    {
        var f = new RegistryFixture();
        f.Registry.Process(TestPackets.ScanResponse(TestPackets.T1, "540064"));
        Assert.Empty(f.Registry.GetDiscoveredMeters());
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 20.9, 48));
        Assert.Equal("Meter", Assert.Single(f.Registry.GetDiscoveredMeters()).Model);
    }

    [Fact]
    public void 非メーターと分かった機器は外れる()
    {
        var f = new RegistryFixture();
        f.Registry.Process(TestPackets.Adv(TestPackets.X1, 20.0, 50));
        f.Registry.Process(TestPackets.ScanResponse(TestPackets.X1, "480064")); // Bot
        Assert.Empty(f.Registry.GetDiscoveredMeters());
        var removed = f.Discovery.Last();
        Assert.Equal(DiscoveryChangeKind.Removed, removed.Kind);
        Assert.Equal(DiscoveryRemovalReason.NotAMeter, removed.RemovalReason);
        f.Registry.Process(TestPackets.Adv(TestPackets.X1, 20.0, 50));
        Assert.Empty(f.Registry.GetDiscoveredMeters());
    }

    [Theory]
    [InlineData(13)]
    [InlineData(16)]
    public void 機種不明で長さが11か12でない製造者データは入れない(int length)
    {
        var f = new RegistryFixture();
        f.Registry.Process(TestPackets.Adv(TestPackets.X1, 20.0, 50, length: length));
        Assert.Empty(f.Registry.GetDiscoveredMeters());
    }

    [Fact]
    public void 機種が既知のメーターなら長さに関係なく入れる()
    {
        var f = new RegistryFixture();
        f.Registry.Process(TestPackets.ScanResponse(TestPackets.X1, "350064")); // '5' Meter Pro CO2
        f.Registry.Process(TestPackets.Adv(TestPackets.X1, 20.0, 50, length: 16));
        Assert.Equal("MeterProCO2", Assert.Single(f.Registry.GetDiscoveredMeters()).Model);
    }

    [Fact]
    public void 埋め込みMACが送信元と違う機器は入れない()
    {
        var f = new RegistryFixture();
        f.Registry.Process(TestPackets.Adv(TestPackets.X1, 20.0, 50, embedded: TestPackets.T1));
        Assert.Empty(f.Registry.GetDiscoveredMeters());
    }

    [Fact]
    public void 無効値の受信では入れない()
    {
        var f = new RegistryFixture();
        f.Registry.Process(TestPackets.Adv(TestPackets.X1, 20.0, 0));
        Assert.Empty(f.Registry.GetDiscoveredMeters());
    }

    [Fact]
    public void 登録済みの機器は入らず_登録すると外れ_解除後の受信で戻る()
    {
        var f = new RegistryFixture();
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 20.9, 48));
        f.Registry.Register(TestPackets.T1);
        Assert.Empty(f.Registry.GetDiscoveredMeters());
        Assert.Equal(DiscoveryRemovalReason.Registered, f.Discovery.Last().RemovalReason);
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 20.9, 48));
        Assert.Empty(f.Registry.GetDiscoveredMeters());
        f.Registry.Unregister(TestPackets.T1);
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 20.9, 48));
        Assert.Single(f.Registry.GetDiscoveredMeters());
    }

    [Fact]
    public void 保持期間を過ぎて受信がなければ外れる()
    {
        var f = new RegistryFixture(new MeterRegistryOptions { DiscoveryRetention = TimeSpan.FromHours(1) });
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 20.9, 48));
        f.Clock.Advance(TimeSpan.FromMinutes(59));
        f.Registry.Tick();
        Assert.Single(f.Registry.GetDiscoveredMeters());
        f.Clock.Advance(TimeSpan.FromMinutes(1));
        f.Registry.Tick();
        Assert.Empty(f.Registry.GetDiscoveredMeters());
        Assert.Equal(DiscoveryRemovalReason.Expired, f.Discovery.Last().RemovalReason);
    }

    [Fact]
    public void 上限を超えるとRSSIの弱いものから捨てる()
    {
        var f = new RegistryFixture(new MeterRegistryOptions { DiscoveryCapacity = 3 });
        for (int i = 1; i <= 3; i++)
            f.Registry.Process(TestPackets.Adv(new MacAddress(0xC0FFEE000000UL + (ulong)i), 20, 50, rssi: (short)(-60 - i * 10)));
        // -70, -80, -90 present; a new -65 evicts -90
        var strong = new MacAddress(0xC0FFEE0000AAUL);
        f.Registry.Process(TestPackets.Adv(strong, 20, 50, rssi: -65));
        var list = f.Registry.GetDiscoveredMeters();
        Assert.Equal(3, list.Count);
        Assert.Contains(list, d => d.Mac == strong);
        Assert.DoesNotContain(list, d => d.Rssi == -90);
        Assert.Equal(DiscoveryRemovalReason.Evicted, f.Discovery.Single(e => e.Kind == DiscoveryChangeKind.Removed).RemovalReason);
    }

    [Fact]
    public void 上限時に新しい機器が最も弱ければ入れない()
    {
        var f = new RegistryFixture(new MeterRegistryOptions { DiscoveryCapacity = 2 });
        f.Registry.Process(TestPackets.Adv(new MacAddress(0xC0FFEE000001UL), 20, 50, rssi: -60));
        f.Registry.Process(TestPackets.Adv(new MacAddress(0xC0FFEE000002UL), 20, 50, rssi: -70));
        f.Registry.Process(TestPackets.Adv(new MacAddress(0xC0FFEE000003UL), 20, 50, rssi: -95));
        Assert.DoesNotContain(f.Registry.GetDiscoveredMeters(), d => d.Rssi == -95);
        Assert.Equal(2, f.Registry.GetDiscoveredMeters().Count);
    }

    [Fact]
    public void 発見リストはMAC順()
    {
        var f = new RegistryFixture();
        f.Registry.Process(TestPackets.Adv(TestPackets.W1, 12.6, 75, length: 12));
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 20.9, 48));
        Assert.Equal(new[] { TestPackets.T1, TestPackets.W1 }, f.Registry.GetDiscoveredMeters().Select(d => d.Mac).ToArray());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void 保持期間と上限の不正値は拒否(int value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MeterRegistry(new MeterRegistryOptions { DiscoveryCapacity = value }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MeterRegistry(new MeterRegistryOptions { DiscoveryRetention = TimeSpan.FromSeconds(value) }));
    }
}
