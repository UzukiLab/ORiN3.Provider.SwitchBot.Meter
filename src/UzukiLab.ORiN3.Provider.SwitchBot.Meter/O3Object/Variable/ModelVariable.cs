using SwitchBot.Meter.ProviderLogic;

namespace UzukiLab.ORiN3.Provider.SwitchBot.Meter.O3Object.Variable;

/// <summary>機種名（Meter / IndoorOutdoorThermoHygrometer / MeterPlus / MeterPro / MeterProCO2 / Unknown）。未取得・途絶中は null。</summary>
public class ModelVariable : MeterVariableBase<string>
{
    private protected override MeterValueKind Kind => MeterValueKind.Model;
}
