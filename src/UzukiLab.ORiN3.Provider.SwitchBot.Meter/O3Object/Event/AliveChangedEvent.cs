using SwitchBot.Meter.ProviderLogic;

namespace UzukiLab.ORiN3.Provider.SwitchBot.Meter.O3Object.Event;

/// <summary>Published once when IsAlive changes (receiving ⇔ stale) while connected (設計書 5.2): { Time, IsAlive, LastReceived }.</summary>
public class AliveChangedEvent : NotificationEventBase<MeterChannel>
{
    private protected override void Attach(MeterChannel source, EventHandler<IDictionary<string, object?>> handler) => source.AliveChanged += handler;

    private protected override void Detach(MeterChannel source, EventHandler<IDictionary<string, object?>> handler) => source.AliveChanged -= handler;
}
