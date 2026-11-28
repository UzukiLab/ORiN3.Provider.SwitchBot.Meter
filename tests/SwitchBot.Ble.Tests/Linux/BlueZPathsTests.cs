using SwitchBot.Ble.Linux;

namespace SwitchBot.Ble.Tests.Linux;

public class BlueZPathsTests
{
    [Theory]
    [InlineData("/org/bluez/hci0/dev_C1_23_45_67_89_AB", 0xC123456789ABUL)]
    [InlineData("/org/bluez/hci1/dev_e4_56_78_9a_bc_de", 0xE456789ABCDEUL)]
    public void TryParseDeviceAddress_Valid(string path, ulong expected)
    {
        Assert.True(BlueZPaths.TryParseDeviceAddress(path, out var a));
        Assert.Equal(expected, a);
    }

    [Theory]
    [InlineData("/org/bluez/hci0")]
    [InlineData("/org/bluez/hci0/dev_C1_23_45_67_89")]
    [InlineData("/org/bluez/hci0/dev_C1_23_45_67_89_AB/service0010")]
    [InlineData("/org/bluez/hci0/dev_ZZ_23_45_67_89_AB")]
    [InlineData("")]
    public void TryParseDeviceAddress_Invalid(string path)
        => Assert.False(BlueZPaths.TryParseDeviceAddress(path, out _));

    [Fact]
    public void IsDeviceOf_ChecksDirectChildOfAdapter()
    {
        Assert.True(BlueZPaths.IsDeviceOf(BZ.Hci0, BZ.TPath));
        Assert.False(BlueZPaths.IsDeviceOf(BZ.Hci1, BZ.TPath));
        Assert.False(BlueZPaths.IsDeviceOf("/org/bluez/hci", BZ.TPath));
        Assert.False(BlueZPaths.IsDeviceOf(BZ.Hci0, BZ.TPath + "/service0010"));
    }

    [Theory]
    [InlineData("C1:23:45:67:89:AB", true, 0xC123456789ABUL)]
    [InlineData("c1:23:45:67:89:ab", true, 0xC123456789ABUL)]
    [InlineData("C1-23-45-67-89-AB", false, 0UL)]
    [InlineData("garbage", false, 0UL)]
    public void TryParseAddressProperty(string text, bool ok, ulong expected)
    {
        Assert.Equal(ok, BlueZPaths.TryParseAddress(text, out var a));
        Assert.Equal(expected, a);
    }

    [Fact]
    public void AdapterName_IsLastSegment()
        => Assert.Equal("hci0", BlueZPaths.AdapterName(BZ.Hci0));
}
