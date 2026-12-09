using SwitchBot.Meter.ProviderLogic;

namespace UzukiLab.ORiN3.Provider.SwitchBot.Meter.O3Object.Variable;

/// <summary>Stale Timeout Seconds 以内に受信していれば true。</summary>
public class IsAliveVariable : MeterVariableBase<bool>
{
    private protected override MeterValueKind Kind => MeterValueKind.IsAlive;
}
