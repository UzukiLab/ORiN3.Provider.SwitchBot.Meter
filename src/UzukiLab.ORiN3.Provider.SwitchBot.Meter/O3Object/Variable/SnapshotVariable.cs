using SwitchBot.Meter.ProviderLogic;

namespace UzukiLab.ORiN3.Provider.SwitchBot.Meter.O3Object.Variable;

/// <summary>同一受信時点の値の組（Dictionary）。</summary>
public class SnapshotVariable : MeterVariableBase<object>
{
    private protected override MeterValueKind Kind => MeterValueKind.Snapshot;
}
