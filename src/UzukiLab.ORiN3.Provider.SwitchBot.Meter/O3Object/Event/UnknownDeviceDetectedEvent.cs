using SwitchBot.Meter.ProviderLogic;

namespace UzukiLab.ORiN3.Provider.SwitchBot.Meter.O3Object.Event;

/// <summary>Published once per MAC when an unregistered SwitchBot meter is first received (設計書 5.3):
/// { Time, MacAddress, Rssi, Model }.</summary>
public class UnknownDeviceDetectedEvent : NotificationEventBase<BluetoothScanner>
{
    private protected override void Attach(BluetoothScanner source, EventHandler<IDictionary<string, object?>> handler) => source.UnknownDeviceDetected += handler;

    private protected override void Detach(BluetoothScanner source, EventHandler<IDictionary<string, object?>> handler) => source.UnknownDeviceDetected -= handler;
}
