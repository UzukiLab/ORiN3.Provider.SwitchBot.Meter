namespace SwitchBot.Ble;

/// <summary>
/// OS specific BLE advertisement receiver (Windows: WinRT watcher, Linux: BlueZ over D-Bus).
/// Implementations raise events on their own threads; handlers must be fast and thread-safe.
/// After StartAsync the source keeps itself running: when the adapter disappears it reports
/// <see cref="BleAdapterState.Unavailable"/> and retries with back-off until StopAsync/DisposeAsync.
/// </summary>
public interface IBleAdvertisementSource : IAsyncDisposable
{
    /// <summary>Backend name for logs, e.g. "WinRT" or "BlueZ".</summary>
    string BackendName { get; }

    /// <summary>False on BlueZ: its discovery API is always active scanning (設計書 2章【決定】).</summary>
    bool SupportsPassive { get; }

    /// <summary>The mode actually in effect (Active on backends that do not support passive).</summary>
    BleScanMode CurrentMode { get; }

    BleAdapterState AdapterState { get; }

    bool IsRunning { get; }

    event EventHandler<BleAdvertisement>? AdvertisementReceived;

    event EventHandler<BleAdapterStateChangedEventArgs>? AdapterStateChanged;

    /// <summary>Starts scanning. Does not throw when the adapter is currently unavailable; it reports
    /// Unavailable and keeps retrying. Throws only for unrecoverable configuration errors.</summary>
    Task StartAsync(BleScanMode mode, CancellationToken cancellationToken = default);

    /// <summary>Switches passive/active. On Windows this is a stop/start of the watcher, so a short gap
    /// in reception is expected (review D12). Ignored (stays Active) when <see cref="SupportsPassive"/> is false.</summary>
    Task SetModeAsync(BleScanMode mode, CancellationToken cancellationToken = default);

    Task StopAsync(CancellationToken cancellationToken = default);
}
