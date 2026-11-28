using SwitchBot.Meter.ProviderLogic;

namespace Azemichi.ORiN3.Provider.SwitchBot.Meter.O3Object.Variable;

/// <summary>最後に受信した広告の RSSI（dBm）。途絶中・未受信は null。</summary>
public class RssiVariable : MeterVariableBase<int?>
{
    private protected override MeterValueKind Kind => MeterValueKind.Rssi;
}
