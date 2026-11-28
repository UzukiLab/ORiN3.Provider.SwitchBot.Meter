using System.Text.Json;
using Design.ORiN3.Provider.V1;
using ORiN3.Provider.Core.Abstract;
using SwitchBot.Meter.ProviderLogic;

namespace Azemichi.ORiN3.Provider.SwitchBot.Meter.O3Object.Controller;

/// <summary>
/// One SwitchBot thermo-hygrometer, a child of <see cref="BluetoothController"/> selected by "MAC Address"
/// (設計書 3.2, same shape as PATLITE WDR's WdtController). ConnectAsync = start receiving, DisconnectAsync = stop.
/// Variables and Events under it receive the <see cref="MeterChannel"/> as fromParent.
/// </summary>
public class ThermoHygrometerController : ControllerBase
{
    private BluetoothScanner? _scanner;
    private MeterChannel? _channel;

    internal MeterChannel Channel => _channel ?? throw new InvalidOperationException("ThermoHygrometerController is not initialized.");

    protected override async Task OnInitializingAsync(JsonElement option, bool needVersionCheck, object? fromParent, CancellationToken token)
    {
        await base.OnInitializingAsync(option, needVersionCheck, fromParent, token).ConfigureAwait(false);
        if (fromParent is not BluetoothScanner scanner)
            throw new InvalidOperationException("ThermoHygrometerController must be created by a BluetoothController.");
        var options = ProviderErrors.Run(() => ThermoHygrometerControllerOptions.Parse(option));
        _channel = ProviderErrors.Run(() => scanner.AddMeter(options));
        _scanner = scanner;
    }

    protected override async Task OnOpeningAsync(JsonElement rootElement, IDictionary<string, object?> argument, CancellationToken token)
    {
        await base.OnOpeningAsync(rootElement, argument, token).ConfigureAwait(false);
        ProviderErrors.Run(Channel.Connect);
    }

    protected override async Task OnClosingAsync(IDictionary<string, object?> argument, CancellationToken token)
    {
        Channel.Disconnect();
        await base.OnClosingAsync(argument, token).ConfigureAwait(false);
    }

    protected override async Task OnDeletingAsync(CancellationToken token)
    {
        if (_scanner is not null && _channel is not null) _scanner.RemoveMeter(_channel);
        await base.OnDeletingAsync(token).ConfigureAwait(false);
    }

    protected override Task<int> OnGettingStatusAsync(int currentStatus, CancellationToken token)
        => base.OnGettingStatusAsync(Channel.ComputeStatus(currentStatus), token);

    protected override Task<IVariable<T>> OnCreatingVariableAsync<T>(string name, string typeName, Type type, string option, object? fromParent, CancellationToken token)
        => base.OnCreatingVariableAsync<T>(name, typeName, type, option, Channel, token);

    protected override Task<IEvent> OnCreatingEventAsync(string name, string typeName, Type type, string option, object? fromParent, CancellationToken token)
        => base.OnCreatingEventAsync(name, typeName, type, option, Channel, token);
}
