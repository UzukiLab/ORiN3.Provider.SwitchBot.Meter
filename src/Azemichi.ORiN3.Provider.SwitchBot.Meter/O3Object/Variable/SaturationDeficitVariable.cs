using SwitchBot.Meter.ProviderLogic;

namespace Azemichi.ORiN3.Provider.SwitchBot.Meter.O3Object.Variable;

/// <summary>飽差。Saturation Deficit Unit（既定 g/m3、kPa は VPD）。途絶中・未受信は null。</summary>
public class SaturationDeficitVariable : MeterVariableBase<double?>
{
    private protected override MeterValueKind Kind => MeterValueKind.SaturationDeficit;
}
