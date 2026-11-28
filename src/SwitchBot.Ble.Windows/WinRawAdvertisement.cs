namespace SwitchBot.Ble.Windows;

/// <summary>Mirror of WinRT <c>BluetoothLEAdvertisementType</c> (same numeric values) so that the mapping
/// logic does not depend on WinRT types.</summary>
public enum WinAdvertisementKind
{
    ConnectableUndirected = 0,
    ConnectableDirected = 1,
    ScannableUndirected = 2,
    NonConnectableUndirected = 3,
    ScanResponse = 4,
    Extended = 5,
}

/// <summary>Plain copy of one WinRT <c>BluetoothLEAdvertisementReceivedEventArgs</c>, taken in the WinRT adapter.</summary>
/// <param name="Address">BluetoothAddress (48 bits, most significant octet first).</param>
/// <param name="Rssi">RawSignalStrengthInDBm (127 = not available).</param>
/// <param name="Timestamp">Timestamp of the report as given by Windows.</param>
/// <param name="Kind">AdvertisementType.</param>
/// <param name="Sections">Advertisement.DataSections (AD type + data).</param>
public sealed record WinRawAdvertisement(
    ulong Address,
    short Rssi,
    DateTimeOffset Timestamp,
    WinAdvertisementKind Kind,
    IReadOnlyList<AdSection> Sections);

/// <summary>Result of checking the default adapter and its radio.</summary>
public readonly record struct WinAdapterProbe(bool Usable, string Reason);
