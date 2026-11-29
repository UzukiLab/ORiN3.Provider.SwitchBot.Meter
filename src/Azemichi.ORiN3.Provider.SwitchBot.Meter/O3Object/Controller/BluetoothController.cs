using System.Text.Json;
using Design.ORiN3.Provider.V1;
using Design.ORiN3.Provider.V1.Base;
using ORiN3.Provider.Core.Abstract;
using SwitchBot.Meter.ProviderLogic;

namespace Azemichi.ORiN3.Provider.SwitchBot.Meter.O3Object.Controller;

/// <summary>
/// Bluetooth receiver = one Bluetooth adapter of the PC (設計書 3.1). ConnectAsync = start scanning,
/// DisconnectAsync = stop. Children: <see cref="ThermoHygrometerController"/>, DiscoveredDevicesVariable,
/// DeviceStatusesVariable, UnknownDeviceDetectedEvent (all receive the <see cref="BluetoothScanner"/> as fromParent).
/// </summary>
public class BluetoothController : ControllerBase
{
    private BluetoothScanner? _scanner;
    private IDisposable? _adapterClaim;

    internal BluetoothScanner Scanner => _scanner ?? throw new InvalidOperationException("BluetoothController is not initialized.");

    protected override async Task OnInitializingAsync(JsonElement option, bool needVersionCheck, object? fromParent, CancellationToken token)
    {
        await base.OnInitializingAsync(option, needVersionCheck, fromParent, token).ConfigureAwait(false);
        var services = fromParent as ProviderServices
            ?? throw new InvalidOperationException("BluetoothController must be created directly under the provider's root object.");
        var options = ProviderErrors.Run(() => BluetoothControllerOptions.Parse(option));
        _adapterClaim = ProviderErrors.Run(() => services.AdapterClaims.Claim(options.AdapterName));
        _scanner = new BluetoothScanner(options, services.SourceProvider, services.ScannerSettings());
    }

    protected override async Task OnOpeningAsync(JsonElement rootElement, IDictionary<string, object?> argument, CancellationToken token)
    {
        await base.OnOpeningAsync(rootElement, argument, token).ConfigureAwait(false);
        await ProviderErrors.RunAsync(() => Scanner.ConnectAsync(token)).ConfigureAwait(false);
    }

    protected override async Task OnClosingAsync(IDictionary<string, object?> argument, CancellationToken token)
    {
        await Scanner.DisconnectAsync(token).ConfigureAwait(false);
        await base.OnClosingAsync(argument, token).ConfigureAwait(false);
    }

    protected override async Task OnDeletingAsync(CancellationToken token)
    {
        if (_scanner is not null) await _scanner.DisposeAsync().ConfigureAwait(false);
        _adapterClaim?.Dispose();
        _adapterClaim = null;
        await base.OnDeletingAsync(token).ConfigureAwait(false);
    }

    protected override Task<int> OnGettingStatusAsync(int currentStatus, CancellationToken token)
        => base.OnGettingStatusAsync(Scanner.ComputeStatus(currentStatus), token);

    protected override Task<IController> OnCreatingControllerAsync(IParent parent, string name, string typeName, Type type, string option, object? fromParent, CancellationToken token)
        => base.OnCreatingControllerAsync(parent, name, typeName, type, option, Scanner, token);

    protected override Task<IVariable<T>> OnCreatingVariableAsync<T>(string name, string typeName, Type type, string option, object? fromParent, CancellationToken token)
        => base.OnCreatingVariableAsync<T>(name, typeName, type, option, Scanner, token);

    protected override Task<IEvent> OnCreatingEventAsync(string name, string typeName, Type type, string option, object? fromParent, CancellationToken token)
        => base.OnCreatingEventAsync(name, typeName, type, option, Scanner, token);
}
