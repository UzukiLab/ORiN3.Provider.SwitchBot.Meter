using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices.WindowsRuntime;
using global::Windows.Devices.Bluetooth;
using global::Windows.Devices.Bluetooth.Advertisement;
using global::Windows.Devices.Radios;

namespace SwitchBot.Ble.Windows.WinRt;

// The only files that touch WinRT. Kept as thin as possible: copy fields out, forward calls.
// Not unit-testable off Windows; verified on hardware (see out/TDD報告.md "実機でしか確かめられない項目").

[ExcludeFromCodeCoverage]
internal sealed class WinRtRuntime : IWinBleRuntime
{
    public async Task<WinAdapterProbe> ProbeAdapterAsync(CancellationToken cancellationToken)
    {
        var adapter = await BluetoothAdapter.GetDefaultAsync().AsTask(cancellationToken).ConfigureAwait(false);
        if (adapter is null) return new WinAdapterProbe(false, "No Bluetooth adapter found.");
        if (!adapter.IsLowEnergySupported) return new WinAdapterProbe(false, "The Bluetooth adapter does not support Bluetooth LE.");
        var radio = await adapter.GetRadioAsync().AsTask(cancellationToken).ConfigureAwait(false);
        if (radio is null) return new WinAdapterProbe(false, "The Bluetooth radio is not accessible (permission?).");
        if (radio.State != RadioState.On) return new WinAdapterProbe(false, $"The Bluetooth radio is {radio.State}.");
        return new WinAdapterProbe(true, "OK");
    }

    public IAdvertisementWatcher CreateWatcher(BleScanMode mode) => new WinRtWatcher(mode);
}

[ExcludeFromCodeCoverage]
internal sealed class WinRtWatcher : IAdvertisementWatcher
{
    private readonly BluetoothLEAdvertisementWatcher _watcher;

    public WinRtWatcher(BleScanMode mode)
    {
        _watcher = new BluetoothLEAdvertisementWatcher
        {
            ScanningMode = mode == BleScanMode.Active ? BluetoothLEScanningMode.Active : BluetoothLEScanningMode.Passive,
        };
        // Hardware test 2026-11-25: without this, Windows raised only ~1 report per device per minute.
        // SamplingInterval = 0 propagates every received event (Microsoft docs, BluetoothSignalStrengthFilter).
        _watcher.SignalStrengthFilter.SamplingInterval = TimeSpan.Zero;
        _watcher.Received += OnReceived;
        _watcher.Stopped += OnStopped;
    }

    public string Status => _watcher.Status.ToString();

    public bool IsAborted => _watcher.Status == BluetoothLEAdvertisementWatcherStatus.Aborted;

    public event Action<WinRawAdvertisement>? Received;

    public event Action<string>? Stopped;

    public void Start() => _watcher.Start();

    public void Stop()
    {
        var s = _watcher.Status;
        if (s == BluetoothLEAdvertisementWatcherStatus.Started || s == BluetoothLEAdvertisementWatcherStatus.Created)
            _watcher.Stop();
    }

    public void Dispose()
    {
        _watcher.Received -= OnReceived;
        _watcher.Stopped -= OnStopped;
    }

    private void OnReceived(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs args)
    {
        var handler = Received;
        if (handler is null) return;
        var src = args.Advertisement.DataSections;
        var sections = new AdSection[src.Count];
        for (int i = 0; i < sections.Length; i++) sections[i] = new AdSection(src[i].DataType, src[i].Data.ToArray());
        handler(new WinRawAdvertisement(
            args.BluetoothAddress,
            args.RawSignalStrengthInDBm,
            args.Timestamp,
            (WinAdvertisementKind)(int)args.AdvertisementType,
            sections));
    }

    private void OnStopped(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementWatcherStoppedEventArgs args)
        => Stopped?.Invoke(args.Error.ToString());
}
