using SwitchBot.Meter.ProviderLogic;

namespace UzukiLab.ORiN3.Provider.SwitchBot.Meter.O3Object.Variable;

/// <summary>ThermoHygrometerController が作られていない SwitchBot 温湿度計の一覧（object[] of Dictionary: MacAddress, Model, Rssi, LastReceived）。</summary>
public class DiscoveredDevicesVariable : BluetoothVariableBase
{
    private protected override object[] Read(BluetoothScanner scanner) => scanner.GetDiscoveredDevices();
}
