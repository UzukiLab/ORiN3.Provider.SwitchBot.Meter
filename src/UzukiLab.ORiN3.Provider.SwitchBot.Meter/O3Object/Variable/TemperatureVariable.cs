using SwitchBot.Meter.ProviderLogic;

namespace UzukiLab.ORiN3.Provider.SwitchBot.Meter.O3Object.Variable;

/// <summary>気温。Temperature Unit（既定 ℃）。途絶中・未受信は null。</summary>
public class TemperatureVariable : MeterVariableBase<double?>
{
    private protected override MeterValueKind Kind => MeterValueKind.Temperature;
}
