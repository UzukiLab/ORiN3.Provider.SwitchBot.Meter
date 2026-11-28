using System.Collections.Concurrent;
using SwitchBot.Ble.Linux;
using static SwitchBot.Ble.Tests.TestWait;

namespace SwitchBot.Ble.Tests.Linux;

public class BlueZBleSourceTests
{
    private static readonly TimeSpan T = TimeSpan.FromSeconds(5);

    private sealed class Harness : IAsyncDisposable
    {
        public readonly ConcurrentQueue<FakeBlueZBus> Buses = new();
        public readonly ConcurrentQueue<Func<FakeBlueZBus, FakeBlueZBus>> Setups = new();
        public readonly ConcurrentQueue<BleAdapterStateChangedEventArgs> States = new();
        public readonly ConcurrentQueue<BleAdvertisement> Advs = new();
        public readonly ConcurrentQueue<(string, bool)> Log = new();
        public BlueZBleSource Source = null!;
        public BlueZObject[] Objects = { BZ.Adapter(BZ.Hci0) };

        public Harness(string? adapter = null, bool removeCached = true, TimeSpan? grace = null)
        {
            Source = new BlueZBleSource(
                new BleSourceOptions
                {
                    AdapterName = adapter,
                    RemoveCachedDevicesOnStart = removeCached,
                    RetryDelays = new[] { TimeSpan.FromMilliseconds(1) },
                    Log = (m, e) => Log.Enqueue((m, e)),
                },
                () =>
                {
                    var bus = new FakeBlueZBus { Objects = Objects };
                    if (Setups.TryDequeue(out var setup)) bus = setup(bus);
                    Buses.Enqueue(bus);
                    return bus;
                })
            {
                DiscoveryRestartGrace = grace ?? TimeSpan.FromMilliseconds(30),
            };
            Source.AdapterStateChanged += (_, e) => States.Enqueue(e);
            Source.AdvertisementReceived += (_, a) => Advs.Enqueue(a);
        }

        public FakeBlueZBus Bus => Buses.Last();

        public ValueTask DisposeAsync() => Source.DisposeAsync();
    }

    [Fact]
    public async Task Identity_BlueZ_AlwaysActive()
    {
        await using var h = new Harness();
        Assert.Equal("BlueZ", h.Source.BackendName);
        Assert.False(h.Source.SupportsPassive);
        Assert.Equal(BleScanMode.Active, h.Source.CurrentMode);
    }

    [Fact]
    public async Task Start_SetsFilterLeDuplicateData_StartsDiscovery_Available()
    {
        await using var h = new Harness();

        await h.Source.StartAsync(BleScanMode.Passive).WaitAsync(T);

        var bus = h.Bus;
        Assert.True(bus.Connected);
        Assert.True(bus.SubscribedBeforeGetManagedObjects);
        var (path, filter) = Assert.Single(bus.Filters);
        Assert.Equal(BZ.Hci0, path);
        Assert.Equal("le", filter["Transport"]);
        Assert.Equal(true, filter["DuplicateData"]);
        Assert.Equal(new[] { BZ.Hci0 }, bus.DiscoveryStarted);
        Assert.Equal(BleAdapterState.Available, h.Source.AdapterState);
        Assert.Equal(BleScanMode.Active, h.Source.CurrentMode);
    }

    [Fact]
    public async Task AdapterName_SelectsThatAdapter()
    {
        await using var h = new Harness(adapter: "hci1");
        h.Objects = new[] { BZ.Adapter(BZ.Hci0), BZ.Adapter(BZ.Hci1) };

        await h.Source.StartAsync(BleScanMode.Active).WaitAsync(T);

        Assert.Equal(new[] { BZ.Hci1 }, h.Bus.DiscoveryStarted);
    }

    [Fact]
    public async Task NoAdapter_Unavailable_ThenRetries()
    {
        await using var h = new Harness();
        h.Objects = Array.Empty<BlueZObject>();

        await h.Source.StartAsync(BleScanMode.Active).WaitAsync(T);
        await Eventually(() => h.Buses.Count >= 2);

        Assert.Equal(BleAdapterState.Unavailable, h.Source.AdapterState);
        Assert.Contains("No Bluetooth adapter", h.States.First().Reason);
        Assert.All(h.Buses.Take(1), b => Assert.True(b.Disposed));
    }

    [Fact]
    public async Task PoweredOff_Unavailable_RecoversWhenPoweredOn()
    {
        await using var h = new Harness();
        h.Objects = new[] { BZ.Adapter(BZ.Hci0, powered: false) };

        await h.Source.StartAsync(BleScanMode.Active).WaitAsync(T);
        Assert.Contains("powered off", h.States.First().Reason);
        Assert.Empty(h.Bus.DiscoveryStarted);

        h.Objects = new[] { BZ.Adapter(BZ.Hci0, powered: true) };
        await Eventually(() => h.Source.AdapterState == BleAdapterState.Available);
    }

    [Fact]
    public async Task BusConnectFails_Unavailable()
    {
        await using var h = new Harness();
        h.Setups.Enqueue(b => { b.ConnectFailure = new IOException("no such file /run/dbus/system_bus_socket"); return b; });

        await h.Source.StartAsync(BleScanMode.Active).WaitAsync(T);

        Assert.Contains("D-Bus", h.States.First().Reason);
        Assert.Contains("system_bus_socket", h.States.First().Reason);
    }

    [Fact]
    public async Task BluetoothdNotRunning_Unavailable()
    {
        await using var h = new Harness();
        h.Setups.Enqueue(b => { b.GetObjectsFailure = new BlueZException("org.freedesktop.DBus.Error.ServiceUnknown", "The name org.bluez was not provided"); return b; });

        await h.Source.StartAsync(BleScanMode.Active).WaitAsync(T);

        Assert.Contains("bluetoothd", h.States.First().Reason);
    }

    [Fact]
    public async Task OtherBlueZError_OnGetObjects_Unavailable_WithErrorName()
    {
        await using var h = new Harness();
        h.Setups.Enqueue(b => { b.GetObjectsFailure = new BlueZException("org.freedesktop.DBus.Error.AccessDenied", "denied"); return b; });

        await h.Source.StartAsync(BleScanMode.Active).WaitAsync(T);

        Assert.Contains("AccessDenied", h.States.First().Reason);
    }

    [Fact]
    public async Task SetDiscoveryFilterFails_Unavailable()
    {
        await using var h = new Harness();
        h.Setups.Enqueue(b => { b.FilterFailure = new BlueZException("org.bluez.Error.NotReady", "Resource Not Ready"); return b; });

        await h.Source.StartAsync(BleScanMode.Active).WaitAsync(T);

        Assert.Contains("SetDiscoveryFilter", h.States.First().Reason);
        Assert.Contains("NotReady", h.States.First().Reason);
    }

    [Fact]
    public async Task StartDiscoveryInProgress_IsAccepted()
    {
        await using var h = new Harness();
        h.Setups.Enqueue(b => { b.StartFailure = new BlueZException("org.bluez.Error.InProgress", "Operation already in progress"); return b; });

        await h.Source.StartAsync(BleScanMode.Active).WaitAsync(T);

        Assert.Equal(BleAdapterState.Available, h.Source.AdapterState);
    }

    [Fact]
    public async Task StartDiscoveryOtherError_Unavailable()
    {
        await using var h = new Harness();
        h.Setups.Enqueue(b => { b.StartFailure = new BlueZException("org.bluez.Error.Failed", "No discovery started"); return b; });

        await h.Source.StartAsync(BleScanMode.Active).WaitAsync(T);

        Assert.Contains("StartDiscovery", h.States.First().Reason);
    }

    [Fact]
    public async Task CachedSwitchBotDevices_AreRemovedBeforeDiscovery_AndNotPublished()
    {
        await using var h = new Harness();
        h.Objects = new[] { BZ.Adapter(BZ.Hci0), BZ.Device(BZ.TPath, "C1:23:45:67:89:AB", mfg: BZ.Mfg(0x0969, BZ.TMfg)) };

        await h.Source.StartAsync(BleScanMode.Active).WaitAsync(T);

        Assert.Equal(new[] { (BZ.Hci0, BZ.TPath) }, h.Bus.Removed);
        Assert.Empty(h.Advs);
    }

    [Fact]
    public async Task CachedDevices_KeptWhenOptionOff()
    {
        await using var h = new Harness(removeCached: false);
        h.Objects = new[] { BZ.Adapter(BZ.Hci0), BZ.Device(BZ.TPath, "C1:23:45:67:89:AB", mfg: BZ.Mfg(0x0969, BZ.TMfg)) };

        await h.Source.StartAsync(BleScanMode.Active).WaitAsync(T);

        Assert.Empty(h.Bus.Removed);
        Assert.Empty(h.Advs);
    }

    [Fact]
    public async Task RemoveDeviceFailure_IsLoggedAndIgnored()
    {
        await using var h = new Harness();
        h.Objects = new[] { BZ.Adapter(BZ.Hci0), BZ.Device(BZ.TPath, "C1:23:45:67:89:AB", mfg: BZ.Mfg(0x0969, BZ.TMfg)) };
        h.Setups.Enqueue(b => { b.RemoveFailure = new BlueZException("org.bluez.Error.DoesNotExist", "gone"); return b; });

        await h.Source.StartAsync(BleScanMode.Active).WaitAsync(T);

        Assert.Equal(BleAdapterState.Available, h.Source.AdapterState);
        Assert.Contains(h.Log, l => l.Item1.Contains("RemoveDevice"));
    }

    [Fact]
    public async Task DeviceSignals_ArePublished()
    {
        await using var h = new Harness();
        await h.Source.StartAsync(BleScanMode.Active).WaitAsync(T);
        var bus = h.Bus;

        var dev = BZ.Device(BZ.WPath, "E4:56:78:9A:BC:DE", mfg: BZ.Mfg(0x0969, BZ.WMfg));
        bus.Handler!.OnInterfacesAdded(dev.Path, dev.Interfaces);
        bus.Handler.OnPropertiesChanged(BZ.WPath, BlueZNames.Device1, BZ.Props(("RSSI", (short)-58), ("ManufacturerData", BZ.Mfg(0x0969, BZ.WMfg))));
        bus.Handler.OnPropertiesChanged(BZ.WPath, BlueZNames.Device1, BZ.Props(("ServiceData", BZ.Svc(BZ.FD3D, BZ.WSvc))));
        bus.Handler.OnInterfacesRemoved(BZ.WPath, new[] { BlueZNames.Device1 });

        Assert.Equal(3, h.Advs.Count);
        Assert.All(h.Advs, a => Assert.Equal(BZ.WAddr, a.Address));
        Assert.Equal(new[] { false, false, true }, h.Advs.Select(a => a.IsScanResponse));
        Assert.All(h.Advs, a => Assert.Equal(DateTimeKind.Utc, a.TimestampUtc.Kind));
    }

    [Fact]
    public async Task SignalsBeforeAdapterIsSelected_AreIgnored()
    {
        await using var h = new Harness();
        h.Setups.Enqueue(b =>
        {
            b.OnGetManagedObjects = () => b.Handler!.OnPropertiesChanged(BZ.TPath, BlueZNames.Device1, BZ.Props(("ManufacturerData", BZ.Mfg(0x0969, BZ.TMfg))));
            return b;
        });

        await h.Source.StartAsync(BleScanMode.Active).WaitAsync(T);

        Assert.Empty(h.Advs);
    }

    [Fact]
    public async Task AdapterPoweredOff_EndsSession_Unavailable_ThenRetries()
    {
        await using var h = new Harness();
        await h.Source.StartAsync(BleScanMode.Active).WaitAsync(T);
        var first = h.Bus;

        first.Handler!.OnPropertiesChanged(BZ.Hci0, BlueZNames.Adapter1, BZ.Props(("Powered", false)));
        await Eventually(() => h.Buses.Count >= 2 && h.Source.AdapterState == BleAdapterState.Available);

        Assert.Contains(h.States, s => s.State == BleAdapterState.Unavailable && s.Reason.Contains("powered off"));
        Assert.True(first.Disposed);
    }

    [Fact]
    public async Task OtherAdapterSignals_DoNotEndSession()
    {
        await using var h = new Harness();
        await h.Source.StartAsync(BleScanMode.Active).WaitAsync(T);

        h.Bus.Handler!.OnPropertiesChanged(BZ.Hci1, BlueZNames.Adapter1, BZ.Props(("Powered", false)));
        h.Bus.Handler.OnInterfacesRemoved(BZ.Hci1, new[] { BlueZNames.Adapter1 });
        h.Bus.Handler.OnPropertiesChanged(BZ.Hci0, BlueZNames.Adapter1, BZ.Props(("Powered", true), ("Alias", "x")));
        await Task.Delay(60);

        Assert.Single(h.Buses);
        Assert.Equal(BleAdapterState.Available, h.Source.AdapterState);
    }

    [Fact]
    public async Task AdapterRemoved_EndsSession()
    {
        await using var h = new Harness();
        await h.Source.StartAsync(BleScanMode.Active).WaitAsync(T);

        h.Bus.Handler!.OnInterfacesRemoved(BZ.Hci0, new[] { BlueZNames.Adapter1 });
        await Eventually(() => h.States.Any(s => s.State == BleAdapterState.Unavailable));

        Assert.Contains("removed", h.States.First(s => s.State == BleAdapterState.Unavailable).Reason);
    }

    [Fact]
    public async Task BusDisconnected_EndsSession()
    {
        await using var h = new Harness();
        await h.Source.StartAsync(BleScanMode.Active).WaitAsync(T);

        h.Bus.Handler!.OnDisconnected("bluetoothd (org.bluez) vanished");
        await Eventually(() => h.States.Any(s => s.State == BleAdapterState.Unavailable));

        Assert.Contains("vanished", h.States.First(s => s.State == BleAdapterState.Unavailable).Reason);
    }

    [Fact]
    public async Task DiscoveringFalse_Persisting_EndsSession()
    {
        await using var h = new Harness(grace: TimeSpan.FromMilliseconds(20));
        await h.Source.StartAsync(BleScanMode.Active).WaitAsync(T);

        h.Bus.Handler!.OnPropertiesChanged(BZ.Hci0, BlueZNames.Adapter1, BZ.Props(("Discovering", false)));
        await Eventually(() => h.States.Any(s => s.State == BleAdapterState.Unavailable));

        Assert.Contains("Discovering", h.States.First(s => s.State == BleAdapterState.Unavailable).Reason);
    }

    [Fact]
    public async Task DiscoveringFalse_ThenTrueWithinGrace_KeepsSession()
    {
        await using var h = new Harness(grace: TimeSpan.FromMilliseconds(300));
        await h.Source.StartAsync(BleScanMode.Active).WaitAsync(T);

        h.Bus.Handler!.OnPropertiesChanged(BZ.Hci0, BlueZNames.Adapter1, BZ.Props(("Discovering", false)));
        h.Bus.Handler.OnPropertiesChanged(BZ.Hci0, BlueZNames.Adapter1, BZ.Props(("Discovering", true)));
        await Task.Delay(500);

        Assert.Single(h.Buses);
        Assert.Equal(BleAdapterState.Available, h.Source.AdapterState);
    }

    [Fact]
    public async Task Stop_StopsDiscovery_AndDisposesBus()
    {
        await using var h = new Harness();
        await h.Source.StartAsync(BleScanMode.Active).WaitAsync(T);

        await h.Source.StopAsync().WaitAsync(T);

        Assert.Equal(new[] { BZ.Hci0 }, h.Bus.DiscoveryStopped);
        Assert.True(h.Bus.Disposed);
        Assert.False(h.Source.IsRunning);
    }

    [Fact]
    public async Task Stop_StopDiscoveryError_IsIgnored()
    {
        await using var h = new Harness();
        h.Setups.Enqueue(b => { b.StopFailure = new BlueZException("org.bluez.Error.Failed", "No discovery started"); return b; });
        await h.Source.StartAsync(BleScanMode.Active).WaitAsync(T);

        await h.Source.StopAsync().WaitAsync(T);

        Assert.False(h.Source.IsRunning);
    }

    [Fact]
    public void Factory_CreatesBlueZSource()
    {
        IBleAdvertisementSourceFactory f = new BleSourceFactory();
        Assert.IsType<BlueZBleSource>(f.Create(new BleSourceOptions()));
    }
}

internal sealed class FakeBlueZBus : IBlueZBus
{
    public BlueZObject[] Objects = Array.Empty<BlueZObject>();
    public Exception? ConnectFailure, GetObjectsFailure, FilterFailure, StartFailure, StopFailure, RemoveFailure;
    public Action? OnGetManagedObjects;
    public IBlueZSignalHandler? Handler;
    public bool Connected, Disposed, SubscribedBeforeGetManagedObjects;
    public readonly List<(string Path, IReadOnlyDictionary<string, object> Filter)> Filters = new();
    public readonly List<string> DiscoveryStarted = new();
    public readonly List<string> DiscoveryStopped = new();
    public readonly List<(string Adapter, string Device)> Removed = new();

    public Task ConnectAsync(CancellationToken cancellationToken)
    {
        if (ConnectFailure is not null) throw ConnectFailure;
        Connected = true;
        return Task.CompletedTask;
    }

    public Task SubscribeAsync(IBlueZSignalHandler handler, CancellationToken cancellationToken)
    {
        Handler = handler;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<BlueZObject>> GetManagedObjectsAsync(CancellationToken cancellationToken)
    {
        SubscribedBeforeGetManagedObjects = Handler is not null;
        OnGetManagedObjects?.Invoke();
        if (GetObjectsFailure is not null) throw GetObjectsFailure;
        return Task.FromResult<IReadOnlyList<BlueZObject>>(Objects);
    }

    public Task SetDiscoveryFilterAsync(string adapterPath, IReadOnlyDictionary<string, object> filter, CancellationToken cancellationToken)
    {
        if (FilterFailure is not null) throw FilterFailure;
        Filters.Add((adapterPath, filter));
        return Task.CompletedTask;
    }

    public Task StartDiscoveryAsync(string adapterPath, CancellationToken cancellationToken)
    {
        if (StartFailure is not null) throw StartFailure;
        DiscoveryStarted.Add(adapterPath);
        return Task.CompletedTask;
    }

    public Task StopDiscoveryAsync(string adapterPath, CancellationToken cancellationToken)
    {
        if (StopFailure is not null) throw StopFailure;
        DiscoveryStopped.Add(adapterPath);
        return Task.CompletedTask;
    }

    public Task RemoveDeviceAsync(string adapterPath, string devicePath, CancellationToken cancellationToken)
    {
        if (RemoveFailure is not null) throw RemoveFailure;
        Removed.Add((adapterPath, devicePath));
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        return ValueTask.CompletedTask;
    }
}
