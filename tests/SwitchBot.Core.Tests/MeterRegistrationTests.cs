namespace SwitchBot.Core.Tests;

/// <summary>機能: Module 相当の登録・解除（review D6/D11/D14）</summary>
public class MeterRegistrationTests
{
    [Fact]
    public void 表記の違うMACで登録しても同一機器として扱う()
    {
        var f = new RegistryFixture();
        f.Registry.Register("e4-56-78-9a-bc-de");
        Assert.True(f.Registry.IsRegistered(MacAddress.Parse("E4:56:78:9A:BC:DE")));
        Assert.Equal(new[] { TestPackets.W1 }, f.Registry.RegisteredMacs);
    }

    [Fact]
    public void 不正なMACの登録はFormatException()
    {
        var f = new RegistryFixture();
        Assert.Throws<FormatException>(() => f.Registry.Register("E4:56:78:9A:BC"));
    }

    [Fact]
    public void 同じMACの二重登録はエラー()
    {
        var f = new RegistryFixture();
        f.Registry.Register(TestPackets.W1);
        Assert.Throws<InvalidOperationException>(() => f.Registry.Register("e456789abcde"));
    }

    [Theory]
    [InlineData(9)]
    [InlineData(0)]
    [InlineData(86401)]
    public void StaleTimeoutSecは10から86400(int sec)
    {
        var f = new RegistryFixture();
        Assert.Throws<ArgumentOutOfRangeException>(() => f.Registry.Register(TestPackets.W1, sec));
    }

    [Fact]
    public void StaleTimeoutSecの既定は300()
    {
        var f = new RegistryFixture();
        f.Registry.Register(TestPackets.W1);
        Assert.Equal(300, f.Registry.GetSnapshot(TestPackets.W1).StaleTimeoutSec);
    }

    [Fact]
    public void 未登録MACのスナップショットは取れない()
    {
        var f = new RegistryFixture();
        Assert.False(f.Registry.TryGetSnapshot(TestPackets.W1, out var s));
        Assert.Null(s);
        Assert.Throws<KeyNotFoundException>(() => f.Registry.GetSnapshot(TestPackets.W1));
    }

    [Fact]
    public void 登録解除ではAliveChangedを出さない()
    {
        var f = new RegistryFixture();
        f.Registry.Register(TestPackets.W1);
        f.Registry.Process(TestPackets.Adv(TestPackets.W1, 12.6, 75));
        f.AliveChanged.Clear();
        Assert.True(f.Registry.Unregister(TestPackets.W1));
        f.Clock.AdvanceSeconds(1000);
        f.Registry.Tick();
        Assert.Empty(f.AliveChanged);
        Assert.False(f.Registry.Unregister(TestPackets.W1));
    }

    [Fact]
    public void 登録解除後の受信ではReceivedを出さない()
    {
        var f = new RegistryFixture();
        f.Registry.Register(TestPackets.W1);
        f.Registry.Unregister(TestPackets.W1);
        f.Registry.Process(TestPackets.Adv(TestPackets.W1, 12.6, 75));
        Assert.Empty(f.Received);
    }
}
