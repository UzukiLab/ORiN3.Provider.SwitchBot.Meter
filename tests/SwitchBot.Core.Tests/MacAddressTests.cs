namespace SwitchBot.Core.Tests;

/// <summary>機能: MACアドレスの解析・正規化（設計書 1.3 / review D6）</summary>
public class MacAddressTests
{
    [Theory]
    [InlineData("E4:56:78:9A:BC:DE")]
    [InlineData("e4:56:78:9a:bc:de")]
    [InlineData("e4-56-78-9a-bc-de")]
    [InlineData("E4-56-78-9A-BC-DE")]
    [InlineData("e456789abcde")]
    [InlineData("  E4:56:78:9A:BC:DE  ")]
    public void 表記ゆれを受け付け_大文字コロン区切りに正規化する(string input)
    {
        var mac = MacAddress.Parse(input);
        Assert.Equal("E4:56:78:9A:BC:DE", mac.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("E4:56:78:9A:BC")]           // 5 octets
    [InlineData("E4:56:78:9A:BC:DE:01")]     // 7 octets
    [InlineData("E4:56:78:9A:BC:DG")]        // non-hex
    [InlineData("E4:56-78:9A:BC:DE")]        // mixed separators
    [InlineData("E456789ABCD")]              // 11 hex digits
    [InlineData("E:E2:E0:08:64:D57")]        // misplaced separators
    [InlineData("E4::56:78:9A:BC:DE")]
    public void 不正な形式は拒否する(string input)
    {
        Assert.False(MacAddress.TryParse(input, out _));
        Assert.Throws<FormatException>(() => MacAddress.Parse(input));
    }

    [Fact]
    public void Null入力はTryParseでfalse()
    {
        Assert.False(MacAddress.TryParse(null, out _));
    }

    [Fact]
    public void 数値表現は先頭オクテットが上位バイト()
    {
        var mac = MacAddress.Parse("E4:56:78:9A:BC:DE");
        Assert.Equal(0xE456789ABCDEUL, mac.Value);
        Assert.Equal(mac, new MacAddress(0xE456789ABCDEUL));
    }

    [Fact]
    public void 製造者データ先頭6バイトからMACを作れる()
    {
        var mac = MacAddress.FromBytes(Hex.Bytes("c123456789ab"));
        Assert.Equal("C1:23:45:67:89:AB", mac.ToString());
    }

    [Fact]
    public void 上位16bitが立った値は拒否する()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MacAddress(0x1_0000_0000_0000UL));
    }

    [Fact]
    public void 同じ機器は表記が違っても等価でハッシュも一致する()
    {
        var a = MacAddress.Parse("e456789abcde");
        var b = MacAddress.Parse("E4-56-78-9A-BC-DE");
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void 抽象層のアドレス書式と一致する()
    {
        Assert.Equal(MacAddress.Parse("c1:23:45:67:89:ab").ToString(), SwitchBot.Ble.BleAddress.Format(0xC123456789ABUL));
    }
}
