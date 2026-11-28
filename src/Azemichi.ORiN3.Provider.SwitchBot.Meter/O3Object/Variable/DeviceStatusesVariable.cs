using SwitchBot.Meter.ProviderLogic;

namespace Azemichi.ORiN3.Provider.SwitchBot.Meter.O3Object.Variable;

/// <summary>登録済み（子 Controller あり）全台の死活（object[] of Dictionary: MacAddress, IsAlive, LastReceived, Rssi）。</summary>
public class DeviceStatusesVariable : BluetoothVariableBase
{
    private protected override object[] Read(BluetoothScanner scanner) => scanner.GetDeviceStatuses();
}
