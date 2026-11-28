using SwitchBot.Ble.Linux;

namespace SwitchBot.Ble.Tests.Linux;

public class BlueZObjectsTests
{
    [Fact]
    public void SelectAdapter_DefaultIsFirstByName()
    {
        var objs = new[] { BZ.Adapter(BZ.Hci1), BZ.Device(BZ.TPath, "C1:23:45:67:89:AB"), BZ.Adapter(BZ.Hci0) };

        var r = BlueZObjects.SelectAdapter(objs, null);

        Assert.True(r.Found);
        Assert.Equal(BZ.Hci0, r.Path);
        Assert.True(r.Powered);
    }

    [Fact]
    public void SelectAdapter_ByName()
    {
        var objs = new[] { BZ.Adapter(BZ.Hci0), BZ.Adapter(BZ.Hci1, powered: false) };

        var r = BlueZObjects.SelectAdapter(objs, "hci1");

        Assert.Equal(BZ.Hci1, r.Path);
        Assert.False(r.Powered);
    }

    [Fact]
    public void SelectAdapter_EmptyName_MeansDefault()
        => Assert.Equal(BZ.Hci0, BlueZObjects.SelectAdapter(new[] { BZ.Adapter(BZ.Hci0) }, "").Path);

    [Fact]
    public void SelectAdapter_NamedMissing_ReasonNamesIt()
    {
        var r = BlueZObjects.SelectAdapter(new[] { BZ.Adapter(BZ.Hci0) }, "hci7");
        Assert.False(r.Found);
        Assert.Contains("hci7", r.Reason);
    }

    [Fact]
    public void SelectAdapter_None()
    {
        var r = BlueZObjects.SelectAdapter(Array.Empty<BlueZObject>(), null);
        Assert.False(r.Found);
        Assert.Contains("No Bluetooth adapter", r.Reason);
    }

    [Fact]
    public void CachedSwitchBotDevicesToRemove_OnlyUnpairedUnconnectedSwitchBotUnderAdapter()
    {
        var objs = new[]
        {
            BZ.Adapter(BZ.Hci0),
            BZ.Device(BZ.TPath, "C1:23:45:67:89:AB", mfg: BZ.Mfg(0x0969, BZ.TMfg)),                     // remove
            BZ.Device(BZ.WPath, "E4:56:78:9A:BC:DE", svc: BZ.Svc(BZ.FD3D, BZ.WSvc)),                    // remove (service data only)
            BZ.Device("/org/bluez/hci0/dev_11_11_11_11_11_11", "11:11:11:11:11:11", paired: true, mfg: BZ.Mfg(0x0969, BZ.TMfg)),     // paired: keep
            BZ.Device("/org/bluez/hci0/dev_22_22_22_22_22_22", "22:22:22:22:22:22", connected: true, mfg: BZ.Mfg(0x0969, BZ.TMfg)),  // connected: keep
            BZ.Device("/org/bluez/hci0/dev_33_33_33_33_33_33", "33:33:33:33:33:33", mfg: BZ.Mfg(0x004C, new byte[] { 1 })),         // not SwitchBot: keep
            BZ.Device("/org/bluez/hci1/dev_44_44_44_44_44_44", "44:44:44:44:44:44", mfg: BZ.Mfg(0x0969, BZ.TMfg)),                  // other adapter
        };

        var remove = BlueZObjects.CachedSwitchBotDevices(objs, BZ.Hci0);

        Assert.Equal(new[] { BZ.TPath, BZ.WPath }, remove);
    }
}
