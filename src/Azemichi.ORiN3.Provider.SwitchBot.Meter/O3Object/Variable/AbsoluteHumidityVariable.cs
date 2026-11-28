using SwitchBot.Meter.ProviderLogic;

namespace Azemichi.ORiN3.Provider.SwitchBot.Meter.O3Object.Variable;

/// <summary>絶対湿度 g/m3。途絶中・未受信は null。</summary>
public class AbsoluteHumidityVariable : MeterVariableBase<double?>
{
    private protected override MeterValueKind Kind => MeterValueKind.AbsoluteHumidity;
}
