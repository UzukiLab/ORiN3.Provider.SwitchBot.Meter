using Design.ORiN3.Provider.V1;
using Design.ORiN3.Provider.V1.Base;
using ORiN3.Provider.Core.Abstract;

namespace Azemichi.ORiN3.Provider.SwitchBot.Meter.O3Object.Root;

/// <summary>
/// Root object (SwitchBot Meter Provider). Creates <see cref="Controller.BluetoothController"/> and hands it the
/// provider's <see cref="ProviderServices"/> as fromParent.
/// </summary>
public class SwitchBotMeterRootObject : RootObjectBase
{
    private readonly Lazy<ProviderServices> _services;

    public SwitchBotMeterRootObject()
    {
        _services = new Lazy<ProviderServices>(CreateServices);
    }

    internal ProviderServices Services => _services.Value;

    /// <summary>Creates the services once per root. Tests override this to use a fake BLE backend.</summary>
    internal virtual ProviderServices CreateServices() => ProviderServices.CreateDefault();

    protected override Task<IController> OnCreatingControllerAsync(IParent parent, string name, string typeName, Type type, string option, object? fromParent, CancellationToken token)
        => base.OnCreatingControllerAsync(parent, name, typeName, type, option, Services, token);
}
