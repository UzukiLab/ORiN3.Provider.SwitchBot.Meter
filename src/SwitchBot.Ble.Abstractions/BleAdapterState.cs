namespace SwitchBot.Ble;

/// <summary>State of the Bluetooth adapter as seen by a backend (review D5).</summary>
public enum BleAdapterState
{
    /// <summary>Not yet determined (before StartAsync).</summary>
    Unknown = 0,
    /// <summary>Adapter present and powered; scanning should be running.</summary>
    Available = 1,
    /// <summary>Adapter off, unplugged, asleep, or the Bluetooth service is gone. The backend keeps retrying.</summary>
    Unavailable = 2,
}

public sealed class BleAdapterStateChangedEventArgs : EventArgs
{
    public BleAdapterStateChangedEventArgs(BleAdapterState state, string reason, DateTime timestampUtc)
    {
        State = state;
        Reason = reason;
        TimestampUtc = timestampUtc;
    }

    public BleAdapterState State { get; }

    /// <summary>Human readable cause (e.g. "Stopped: RadioNotAvailable", "Powered=false", "bluetoothd vanished").</summary>
    public string Reason { get; }

    public DateTime TimestampUtc { get; }
}
