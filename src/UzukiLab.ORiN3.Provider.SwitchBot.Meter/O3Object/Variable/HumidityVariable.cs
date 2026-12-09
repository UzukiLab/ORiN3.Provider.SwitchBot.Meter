using SwitchBot.Meter.ProviderLogic;

namespace UzukiLab.ORiN3.Provider.SwitchBot.Meter.O3Object.Variable;

/// <summary>相対湿度 %。途絶中・未受信は null。</summary>
public class HumidityVariable : MeterVariableBase<double?>
{
    private protected override MeterValueKind Kind => MeterValueKind.Humidity;
}
