using SwitchBot.Meter.ProviderLogic;

namespace UzukiLab.ORiN3.Provider.SwitchBot.Meter.O3Object.Event;

/// <summary>Published on every temperature/humidity reception while the ThermoHygrometerController is connected
/// (設計書 5.1): { Time, Temperature, Humidity, DewPoint, SaturationDeficit, Rssi }.</summary>
public class MeasurementReceivedEvent : NotificationEventBase<MeterChannel>
{
    private protected override void Attach(MeterChannel source, EventHandler<IDictionary<string, object?>> handler) => source.MeasurementReceived += handler;

    private protected override void Detach(MeterChannel source, EventHandler<IDictionary<string, object?>> handler) => source.MeasurementReceived -= handler;
}
