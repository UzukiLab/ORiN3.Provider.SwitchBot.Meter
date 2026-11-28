using SwitchBot.Meter.ProviderLogic;

namespace Azemichi.ORiN3.Provider.SwitchBot.Meter.O3Object.Variable;

/// <summary>電池残量 %（アクティブスキャンで取得）。途絶すると次の取得まで null。</summary>
public class BatteryVariable : MeterVariableBase<int?>
{
    private protected override MeterValueKind Kind => MeterValueKind.Battery;
}
