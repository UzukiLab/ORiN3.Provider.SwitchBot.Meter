using SwitchBot.Ble.Linux;

namespace SwitchBot.Ble.Tests.Linux;

public class BlueZDeviceTrackerTests
{
    private static readonly DateTime Now = new(2026, 11, 25, 3, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Fd3d = BluetoothUuid.FromShort(0xFD3D);

    private static BlueZDeviceTracker NewTracker() => new(BZ.Hci0);

    [Fact]
    public void InterfacesAdded_DeviceWithManufacturerData_IsOneAdvertisement()
    {
        var t = NewTracker();
        var dev = BZ.Device(BZ.TPath, "C1:23:45:67:89:AB", mfg: BZ.Mfg(0x0969, BZ.TMfg));

        var adv = t.OnInterfacesAdded(dev.Path, dev.Interfaces, Now);

        Assert.NotNull(adv);
        Assert.Equal(BZ.TAddr, adv!.Address);
        Assert.Equal((short)-70, adv.Rssi);
        Assert.False(adv.IsScanResponse);
        Assert.Equal(BleScanMode.Active, adv.ScanMode);
        Assert.Equal(Now, adv.TimestampUtc);
        Assert.Equal(BZ.TMfg, adv.ManufacturerData[0x0969]);
        Assert.Empty(adv.ServiceData);
    }

    [Fact]
    public void InterfacesAdded_WithoutAddressProperty_UsesPath()
    {
        var t = NewTracker();
        var ifaces = BZ.Ifaces((BlueZNames.Device1, BZ.Props(("ManufacturerData", BZ.Mfg(0x0969, BZ.TMfg)))));

        var adv = t.OnInterfacesAdded(BZ.TPath, ifaces, Now);

        Assert.Equal(BZ.TAddr, adv!.Address);
        Assert.Null(adv.Rssi);
    }

    [Fact]
    public void InterfacesAdded_ServiceDataOnly_IsScanResponse()
    {
        var t = NewTracker();
        var dev = BZ.Device(BZ.WPath, "E4:56:78:9A:BC:DE", svc: BZ.Svc(BZ.FD3D, BZ.WSvc));

        var adv = t.OnInterfacesAdded(dev.Path, dev.Interfaces, Now);

        Assert.True(adv!.IsScanResponse);
        Assert.Equal(BZ.WSvc, adv.ServiceData[Fd3d]);
    }

    [Fact]
    public void InterfacesAdded_NoPayload_ReturnsNull_ButRemembersRssi()
    {
        var t = NewTracker();
        var dev = BZ.Device(BZ.TPath, "C1:23:45:67:89:AB");
        Assert.Null(t.OnInterfacesAdded(dev.Path, dev.Interfaces, Now));

        var adv = t.OnPropertiesChanged(BZ.TPath, BlueZNames.Device1, BZ.Props(("ManufacturerData", BZ.Mfg(0x0969, BZ.TMfg))), Now);

        Assert.Equal((short)-70, adv!.Rssi);
    }

    [Fact]
    public void InterfacesAdded_OtherAdapterOrNonDevice_Ignored()
    {
        var t = NewTracker();
        var other = BZ.Device("/org/bluez/hci1/dev_C1_23_45_67_89_AB", "C1:23:45:67:89:AB", mfg: BZ.Mfg(0x0969, BZ.TMfg));
        Assert.Null(t.OnInterfacesAdded(other.Path, other.Interfaces, Now));
        Assert.Null(t.OnInterfacesAdded(BZ.Hci0, BZ.Adapter(BZ.Hci0).Interfaces, Now));
    }

    [Fact]
    public void PropertiesChanged_ManufacturerDataWithRssi_UsesThatRssi()
    {
        var t = NewTracker();
        var adv = t.OnPropertiesChanged(BZ.TPath, BlueZNames.Device1,
            BZ.Props(("RSSI", (short)-55), ("ManufacturerData", BZ.Mfg(0x0969, BZ.TMfg))), Now);

        Assert.Equal(BZ.TAddr, adv!.Address);
        Assert.Equal((short)-55, adv.Rssi);
        Assert.False(adv.IsScanResponse);
    }

    [Fact]
    public void PropertiesChanged_RssiOnly_ReturnsNull_AndUpdatesLastRssi()
    {
        var t = NewTracker();
        Assert.Null(t.OnPropertiesChanged(BZ.TPath, BlueZNames.Device1, BZ.Props(("RSSI", (short)-80)), Now));

        var adv = t.OnPropertiesChanged(BZ.TPath, BlueZNames.Device1, BZ.Props(("ManufacturerData", BZ.Mfg(0x0969, BZ.TMfg))), Now);

        Assert.Equal((short)-80, adv!.Rssi);
    }

    [Fact]
    public void PropertiesChanged_ServiceDataOnly_IsScanResponse()
    {
        var t = NewTracker();
        var adv = t.OnPropertiesChanged(BZ.TPath, BlueZNames.Device1, BZ.Props(("ServiceData", BZ.Svc(BZ.FD3D, BZ.TSvc))), Now);

        Assert.True(adv!.IsScanResponse);
        Assert.Empty(adv.ManufacturerData);
        Assert.Equal(BZ.TSvc, adv.ServiceData[Fd3d]);
    }

    [Fact]
    public void PropertiesChanged_BothInOneSignal_IsCombinedAdvertisement()
    {
        var t = NewTracker();
        var adv = t.OnPropertiesChanged(BZ.TPath, BlueZNames.Device1,
            BZ.Props(("ManufacturerData", BZ.Mfg(0x0969, BZ.TMfg)), ("ServiceData", BZ.Svc(BZ.FD3D, BZ.TSvc))), Now);

        Assert.False(adv!.IsScanResponse);
        Assert.Single(adv.ManufacturerData);
        Assert.Single(adv.ServiceData);
    }

    [Fact]
    public void PropertiesChanged_OnlyCarriesWhatChanged_NoCachedServiceDataIsAttached()
    {
        // review D9: use signal deltas only; a later ADV must not re-send an earlier scan response.
        var t = NewTracker();
        t.OnPropertiesChanged(BZ.TPath, BlueZNames.Device1, BZ.Props(("ServiceData", BZ.Svc(BZ.FD3D, BZ.TSvc))), Now);

        var adv = t.OnPropertiesChanged(BZ.TPath, BlueZNames.Device1, BZ.Props(("ManufacturerData", BZ.Mfg(0x0969, BZ.TMfg))), Now);

        Assert.Empty(adv!.ServiceData);
    }

    [Fact]
    public void PropertiesChanged_OtherInterfaceOrAdapterOrPath_Ignored()
    {
        var t = NewTracker();
        var mfg = BZ.Props(("ManufacturerData", BZ.Mfg(0x0969, BZ.TMfg)));
        Assert.Null(t.OnPropertiesChanged(BZ.TPath, "org.bluez.Battery1", mfg, Now));
        Assert.Null(t.OnPropertiesChanged("/org/bluez/hci1/dev_C1_23_45_67_89_AB", BlueZNames.Device1, mfg, Now));
        Assert.Null(t.OnPropertiesChanged(BZ.TPath + "/service0010", BlueZNames.Device1, mfg, Now));
    }

    [Fact]
    public void InterfacesRemoved_ForgetsDevice()
    {
        var t = NewTracker();
        t.OnPropertiesChanged(BZ.TPath, BlueZNames.Device1, BZ.Props(("RSSI", (short)-80)), Now);

        t.OnInterfacesRemoved(BZ.TPath, new[] { BlueZNames.Device1 });
        var adv = t.OnPropertiesChanged(BZ.TPath, BlueZNames.Device1, BZ.Props(("ManufacturerData", BZ.Mfg(0x0969, BZ.TMfg))), Now);

        Assert.Null(adv!.Rssi);
        Assert.Equal(1, t.TrackedCount); // re-created by the last signal
    }

    [Fact]
    public void InterfacesRemoved_OtherInterface_KeepsDevice()
    {
        var t = NewTracker();
        t.OnPropertiesChanged(BZ.TPath, BlueZNames.Device1, BZ.Props(("RSSI", (short)-80)), Now);
        t.OnInterfacesRemoved(BZ.TPath, new[] { "org.bluez.Battery1" });
        Assert.Equal(1, t.TrackedCount);
    }

    [Fact]
    public void MalformedValues_AreIgnoredWithoutThrowing()
    {
        var t = NewTracker();
        var weird = BZ.Props(
            ("RSSI", "not a number"),
            ("ManufacturerData", new Dictionary<object, object?> { ["bad key"] = BZ.TMfg, [(ushort)1] = "not bytes", [(ushort)0x0969] = BZ.TMfg }),
            ("ServiceData", new Dictionary<object, object?> { ["not-a-uuid"] = BZ.TSvc, [(ushort)5] = BZ.TSvc, [BZ.FD3D] = 12 }));

        var adv = t.OnPropertiesChanged(BZ.TPath, BlueZNames.Device1, weird, Now);

        Assert.NotNull(adv);
        Assert.Null(adv!.Rssi);
        Assert.Equal(new ushort[] { 0x0969 }, adv.ManufacturerData.Keys);
        Assert.Empty(adv.ServiceData);
    }

    [Fact]
    public void ManufacturerDataNotADictionary_Ignored()
    {
        var t = NewTracker();
        Assert.Null(t.OnPropertiesChanged(BZ.TPath, BlueZNames.Device1, BZ.Props(("ManufacturerData", 5)), Now));
    }

    [Fact]
    public void RssiAsOtherIntegerType_IsAccepted()
    {
        var t = NewTracker();
        var adv = t.OnPropertiesChanged(BZ.TPath, BlueZNames.Device1,
            BZ.Props(("RSSI", -66), ("ManufacturerData", BZ.Mfg(0x0969, BZ.TMfg))), Now);
        Assert.Equal((short)-66, adv!.Rssi);
    }

    [Fact]
    public void ServiceData_UppercaseUuid_Accepted()
    {
        var t = NewTracker();
        var adv = t.OnPropertiesChanged(BZ.TPath, BlueZNames.Device1, BZ.Props(("ServiceData", BZ.Svc(BZ.FD3D.ToUpperInvariant(), BZ.TSvc))), Now);
        Assert.True(adv!.ServiceData.ContainsKey(Fd3d));
    }

    [Fact]
    public void Reset_ClearsAllDevices()
    {
        var t = NewTracker();
        t.OnPropertiesChanged(BZ.TPath, BlueZNames.Device1, BZ.Props(("RSSI", (short)-80)), Now);
        t.Reset();
        Assert.Equal(0, t.TrackedCount);
    }
}
