namespace SwitchBot.Ble.Windows;

/// <summary>The only things the Windows backend needs from WinRT. Implemented by <c>WinRt/WinRtRuntime</c>;
/// replaced by fakes in tests so that the session logic runs on any OS.</summary>
public interface IWinBleRuntime
{
    /// <summary>Default adapter present, LE capable and radio on?</summary>
    Task<WinAdapterProbe> ProbeAdapterAsync(CancellationToken cancellationToken);

    IAdvertisementWatcher CreateWatcher(BleScanMode mode);
}

/// <summary>Thin wrapper over one <c>BluetoothLEAdvertisementWatcher</c>.</summary>
public interface IAdvertisementWatcher : IDisposable
{
    /// <summary>Watcher status name (Created/Started/Stopping/Stopped/Aborted).</summary>
    string Status { get; }

    bool IsAborted { get; }

    event Action<WinRawAdvertisement>? Received;

    /// <summary>Raised with the <c>BluetoothError</c> name ("Success" after Stop()).</summary>
    event Action<string>? Stopped;

    void Start();

    void Stop();
}
