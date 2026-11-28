using SwitchBot.Meter.ProviderLogic;

namespace Azemichi.ORiN3.Provider.SwitchBot.Meter.O3Object.Variable;

/// <summary>最後に温湿度を受信した日時（UTC）。途絶中も最後の受信日時を返す。未受信は null。</summary>
public class LastReceivedVariable : MeterVariableBase<DateTime?>
{
    private protected override MeterValueKind Kind => MeterValueKind.LastReceived;
}
