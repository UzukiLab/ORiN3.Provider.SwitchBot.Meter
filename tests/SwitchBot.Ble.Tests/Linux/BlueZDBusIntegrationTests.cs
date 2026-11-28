using System.Collections.Concurrent;
using SwitchBot.Ble.Linux;
using SwitchBot.Ble.Linux.DBus;
using Tmds.DBus.Protocol;
using static SwitchBot.Ble.Tests.TestWait;

namespace SwitchBot.Ble.Tests.Linux;

/// <summary>
/// Real Tmds.DBus.Protocol marshalling (BlueZDBusBus) against a mock org.bluez on a private dbus-daemon.
/// Verifies method signatures, the a{oa{sa{sv}}} / a{qv} / a{sv} decoding and signal subscriptions —
/// everything except real bluetoothd behaviour (see 実機確認項目).
/// </summary>
public class BlueZDBusIntegrationTests
{
    private static readonly TimeSpan T = TimeSpan.FromSeconds(10);

    private static BlueZBleSource NewSource(string address, ConcurrentQueue<BleAdapterStateChangedEventArgs> states, ConcurrentQueue<BleAdvertisement> advs)
    {
        var src = new BlueZBleSource(
            new BleSourceOptions { RetryDelays = new[] { TimeSpan.FromMilliseconds(50) } },
            () => new BlueZDBusBus(address));
        src.AdapterStateChanged += (_, e) => states.Enqueue(e);
        src.AdvertisementReceived += (_, a) => advs.Enqueue(a);
        return src;
    }

    [DBusFact]
    public async Task FullSession_FilterDiscoveryRemoveSignalsAndStop()
    {
        using var dbus = new PrivateDBus();
        await using var bluez = await MockBlueZ.StartAsync(dbus.Address);
        var states = new ConcurrentQueue<BleAdapterStateChangedEventArgs>();
        var advs = new ConcurrentQueue<BleAdvertisement>();
        await using var src = NewSource(dbus.Address, states, advs);

        await src.StartAsync(BleScanMode.Active).WaitAsync(T);

        Assert.Equal(BleAdapterState.Available, src.AdapterState);
        var filter = Assert.Single(bluez.Filters);
        Assert.Equal("le", filter["Transport"]);
        Assert.Equal(true, filter["DuplicateData"]);
        Assert.Equal(new[] { BZ.TPath }, bluez.RemovedDevices);
        Assert.Equal(new[] { "GetManagedObjects", "RemoveDevice", "SetDiscoveryFilter", "StartDiscovery" }, bluez.Calls);

        bluez.EmitInterfacesAdded(BZ.WPath, BlueZNames.Device1, new Dictionary<string, VariantValue>
        {
            ["Address"] = "E4:56:78:9A:BC:DE",
            ["RSSI"] = VariantValue.Int16(-64),
            ["ManufacturerData"] = MockBlueZ.Mfg(0x0969, BZ.WMfg),
        });
        bluez.EmitPropertiesChanged(BZ.WPath, BlueZNames.Device1, new Dictionary<string, VariantValue>
        {
            ["ServiceData"] = MockBlueZ.Svc(BZ.FD3D, BZ.WSvc),
        });
        await Eventually(() => advs.Count >= 2, 5000);

        var a = advs.ToArray();
        Assert.Equal(BZ.WAddr, a[0].Address);
        Assert.Equal((short)-64, a[0].Rssi);
        Assert.Equal(BZ.WMfg, a[0].ManufacturerData[0x0969]);
        Assert.False(a[0].IsScanResponse);
        Assert.True(a[1].IsScanResponse);
        Assert.Equal(BZ.WSvc, a[1].ServiceData[BluetoothUuid.FromShort(0xFD3D)]);
        Assert.Equal((short)-64, a[1].Rssi);

        await src.StopAsync().WaitAsync(T);
        await Eventually(() => bluez.Calls.Contains("StopDiscovery"), 5000);
    }

    [DBusFact]
    public async Task AdapterPoweredOff_Signal_EndsSession()
    {
        using var dbus = new PrivateDBus();
        await using var bluez = await MockBlueZ.StartAsync(dbus.Address);
        var states = new ConcurrentQueue<BleAdapterStateChangedEventArgs>();
        await using var src = NewSource(dbus.Address, states, new());
        await src.StartAsync(BleScanMode.Active).WaitAsync(T);

        bluez.EmitPropertiesChanged(BZ.Hci0, BlueZNames.Adapter1, new Dictionary<string, VariantValue> { ["Powered"] = false });
        await Eventually(() => states.Any(s => s.State == BleAdapterState.Unavailable), 5000);

        Assert.Contains("powered off", states.First(s => s.State == BleAdapterState.Unavailable).Reason);
    }

    [DBusFact]
    public async Task BluetoothdLeavesBus_Unavailable_ThenNotRunning()
    {
        using var dbus = new PrivateDBus();
        var bluez = await MockBlueZ.StartAsync(dbus.Address);
        var states = new ConcurrentQueue<BleAdapterStateChangedEventArgs>();
        await using var src = NewSource(dbus.Address, states, new());
        await src.StartAsync(BleScanMode.Active).WaitAsync(T);

        await bluez.DisposeAsync();
        await Eventually(() => states.Any(s => s.State == BleAdapterState.Unavailable), 5000);

        Assert.Contains("org.bluez", states.First(s => s.State == BleAdapterState.Unavailable).Reason);
    }

    [DBusFact]
    public async Task NoBluetoothd_ServiceUnknown_Unavailable()
    {
        using var dbus = new PrivateDBus();
        var states = new ConcurrentQueue<BleAdapterStateChangedEventArgs>();
        await using var src = NewSource(dbus.Address, states, new());

        await src.StartAsync(BleScanMode.Active).WaitAsync(T);

        Assert.Equal(BleAdapterState.Unavailable, src.AdapterState);
        Assert.Contains("bluetoothd", states.First().Reason);
    }

    [DBusFact]
    public async Task StartDiscoveryError_IsTranslatedToBlueZException()
    {
        using var dbus = new PrivateDBus();
        await using var bluez = await MockBlueZ.StartAsync(dbus.Address);
        bluez.StartDiscoveryError = "org.bluez.Error.NotReady";
        var states = new ConcurrentQueue<BleAdapterStateChangedEventArgs>();
        await using var src = NewSource(dbus.Address, states, new());

        await src.StartAsync(BleScanMode.Active).WaitAsync(T);

        Assert.Contains("org.bluez.Error.NotReady", states.First().Reason);
    }

    [DBusFact]
    public async Task EndToEnd_MockBlueZ_ToMeterRegistry_RealWPackets()
    {
        // 'w' captures from 仕様書 2.2/2.3: 12.6 °C / 75 %, battery 96 %, model 'w'.
        using var dbus = new PrivateDBus();
        await using var bluez = await MockBlueZ.StartAsync(dbus.Address);
        var src = new BlueZBleSource(new BleSourceOptions(), () => new BlueZDBusBus(dbus.Address));
        var registry = new SwitchBot.Core.MeterRegistry();
        registry.Register("e456789abcde");
        await using var coordinator = new SwitchBot.Core.MeterScanCoordinator(src, registry);
        await coordinator.StartAsync().WaitAsync(T);

        bluez.EmitInterfacesAdded(BZ.WPath, BlueZNames.Device1, new Dictionary<string, VariantValue>
        {
            ["Address"] = "E4:56:78:9A:BC:DE",
            ["RSSI"] = VariantValue.Int16(-62),
            ["ManufacturerData"] = MockBlueZ.Mfg(0x0969, BZ.WMfg),
        });
        bluez.EmitPropertiesChanged(BZ.WPath, BlueZNames.Device1, new Dictionary<string, VariantValue>
        {
            ["ServiceData"] = MockBlueZ.Svc(BZ.FD3D, BZ.WSvc),
        });
        await Eventually(() => registry.GetSnapshot(SwitchBot.Core.MacAddress.Parse("E4:56:78:9A:BC:DE")).Battery is not null, 5000);

        var snap = registry.GetSnapshot(SwitchBot.Core.MacAddress.Parse("E4:56:78:9A:BC:DE"));
        Assert.True(snap.IsAlive);
        Assert.Equal(12.6, snap.TemperatureC);
        Assert.Equal(75, snap.Humidity);
        Assert.Equal(-62, snap.Rssi);
        Assert.Equal(96, snap.Battery);
        Assert.Equal("IndoorOutdoorThermoHygrometer", snap.Model);
    }

    [Fact]
    public async Task BadAddress_ConnectFails_Unavailable()
    {
        var states = new ConcurrentQueue<BleAdapterStateChangedEventArgs>();
        await using var src = NewSource("unix:path=/nonexistent/sbmeter-test-bus", states, new());

        await src.StartAsync(BleScanMode.Active).WaitAsync(T);

        Assert.Contains("D-Bus system bus is not reachable", states.First().Reason);
    }
}
