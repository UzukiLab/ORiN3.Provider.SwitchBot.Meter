using SwitchBot.Ble;
using SwitchBot.Ble.Loader;

namespace SwitchBot.Meter.ProviderLogic;

/// <summary>Creates the OS BLE backend (replaceable in tests).</summary>
public interface IBleSourceProvider
{
    IBleAdvertisementSource Create(BleSourceOptions options);
}

/// <summary>Production provider: <see cref="BleBackendLoader"/> picks SwitchBot.Ble.Windows.dll / SwitchBot.Ble.Linux.dll
/// from the provider's own folder at run time (設計書 2章 案A, no install scripts).</summary>
public sealed class LoaderBleSourceProvider : IBleSourceProvider
{
    public IBleAdvertisementSource Create(BleSourceOptions options) => BleBackendLoader.Create(options);
}

/// <summary>
/// One BluetoothController per adapter (0x10100202). Process wide, because a provider process can host several
/// root objects. Windows has a single adapter for WinRT, so the adapter name is ignored there.
/// </summary>
public sealed class AdapterClaims
{
    private readonly object _gate = new();
    private readonly Dictionary<string, object> _claims = new(StringComparer.Ordinal);
    private readonly bool _isWindows;

    public AdapterClaims(bool isWindows) { _isWindows = isWindows; }

    public static AdapterClaims Shared { get; } = new(OperatingSystem.IsWindows());

    public IDisposable Claim(string adapterName)
    {
        var key = _isWindows ? "" : adapterName.Trim();
        var token = new object();
        lock (_gate)
        {
            if (_claims.ContainsKey(key))
                throw new MeterProviderException(ProviderResultCodes.AdapterAlreadyInUse,
                    key.Length == 0
                        ? "A BluetoothController for the default Bluetooth adapter already exists. Only one BluetoothController per adapter can be created."
                        : $"A BluetoothController for adapter \"{key}\" already exists. Only one BluetoothController per adapter can be created.");
            _claims.Add(key, token);
        }
        return new Release(this, key, token);
    }

    private sealed class Release : IDisposable
    {
        private readonly AdapterClaims _owner;
        private readonly string _key;
        private readonly object _token;

        public Release(AdapterClaims owner, string key, object token) { _owner = owner; _key = key; _token = token; }

        public void Dispose()
        {
            lock (_owner._gate)
            {
                if (_owner._claims.TryGetValue(_key, out var t) && ReferenceEquals(t, _token)) _owner._claims.Remove(_key);
            }
        }
    }
}
