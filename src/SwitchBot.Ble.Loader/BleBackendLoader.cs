using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

namespace SwitchBot.Ble.Loader;

public enum BleBackendKind
{
    Windows,
    Linux,
}

/// <summary>Which file and factory type implement the backend for an OS.</summary>
public sealed record BleBackendDescriptor(BleBackendKind Kind, string AssemblyFileName, string FactoryTypeName);

/// <summary>OS facts used for backend selection (injectable for tests).</summary>
/// <param name="WindowsVersionSupported">Windows 10 version 1809 (10.0.17763) or later.</param>
public sealed record PlatformInfo(bool IsWindows, bool IsLinux, bool WindowsVersionSupported, string Description)
{
    public static PlatformInfo Current => new(
        OperatingSystem.IsWindows(),
        OperatingSystem.IsLinux(),
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763),
        RuntimeInformation.OSDescription);
}

public sealed class BleBackendLoaderOptions
{
    /// <summary>Directory holding the backend DLLs and their dependencies. Default: the loader's own directory.</summary>
    public string? BackendDirectory { get; init; }

    /// <summary>Default: <see cref="PlatformInfo.Current"/>.</summary>
    public PlatformInfo? Platform { get; init; }
}

/// <summary>A backend could not be loaded (file missing, not an assembly, no factory type, wrong contract).</summary>
public sealed class BleBackendLoadException : Exception
{
    public BleBackendLoadException(BleBackendKind kind, string assemblyPath, string message, Exception? inner = null)
        : base(message, inner)
    {
        Kind = kind;
        AssemblyPath = assemblyPath;
    }

    public BleBackendKind Kind { get; }

    public string AssemblyPath { get; }
}

/// <summary>
/// Runtime backend selection (設計書 2章 案A): <c>OperatingSystem.IsWindows()/IsLinux()</c> → load
/// SwitchBot.Ble.Windows.dll or SwitchBot.Ble.Linux.dll from the backend directory into its own
/// <see cref="AssemblyLoadContext"/> (dependencies such as Tmds.DBus.Protocol or Microsoft.Windows.SDK.NET are
/// resolved from that directory; the contract assembly SwitchBot.Ble.Abstractions is shared with the host),
/// then instantiate the well-known <c>SwitchBot.Ble.{Backend}.BleSourceFactory</c>.
/// </summary>
public static class BleBackendLoader
{
    private static readonly ConcurrentDictionary<string, Assembly> Loaded = new(StringComparer.Ordinal);
    private static readonly object LoadGate = new();

    public static string DefaultBackendDirectory
        => Path.GetDirectoryName(typeof(BleBackendLoader).Assembly.Location) is { Length: > 0 } d ? d : AppContext.BaseDirectory;

    public static BleBackendDescriptor SelectBackend(PlatformInfo platform)
    {
        ArgumentNullException.ThrowIfNull(platform);
        if (platform.IsWindows)
        {
            if (!platform.WindowsVersionSupported)
                throw new PlatformNotSupportedException(
                    $"SwitchBot BLE needs Windows 10 version 1809 (10.0.17763) or later for BluetoothLEAdvertisementWatcher. This OS: {platform.Description}.");
            return new BleBackendDescriptor(BleBackendKind.Windows, "SwitchBot.Ble.Windows.dll", "SwitchBot.Ble.Windows.BleSourceFactory");
        }
        if (platform.IsLinux)
            return new BleBackendDescriptor(BleBackendKind.Linux, "SwitchBot.Ble.Linux.dll", "SwitchBot.Ble.Linux.BleSourceFactory");
        throw new PlatformNotSupportedException(
            $"SwitchBot BLE supports Windows 10/11 (WinRT) and Linux (BlueZ) only. This OS is not supported: {platform.Description}.");
    }

    public static IBleAdvertisementSourceFactory LoadFactory(BleBackendLoaderOptions? options = null)
    {
        var platform = options?.Platform ?? PlatformInfo.Current;
        var d = SelectBackend(platform);
        var dir = Path.GetFullPath(options?.BackendDirectory ?? DefaultBackendDirectory);
        var path = Path.Combine(dir, d.AssemblyFileName);

        if (!File.Exists(path))
            throw new BleBackendLoadException(d.Kind, path,
                $"The {d.Kind} BLE backend '{d.AssemblyFileName}' was not found in '{dir}'. " +
                $"Deploy it (with its dependencies) next to SwitchBot.Ble.Loader.dll or set BackendDirectory.");

        Assembly asm;
        try { asm = LoadOnce(path); }
        catch (Exception ex) when (ex is BadImageFormatException or FileLoadException or FileNotFoundException)
        {
            throw new BleBackendLoadException(d.Kind, path, $"'{path}' could not be loaded as a .NET assembly: {ex.Message}", ex);
        }

        var type = asm.GetType(d.FactoryTypeName, throwOnError: false);
        if (type is null)
            throw new BleBackendLoadException(d.Kind, path,
                $"'{path}' does not contain {d.FactoryTypeName}. Is it the right build " +
                $"({(d.Kind == BleBackendKind.Windows ? "net8.0-windows10.0.19041.0" : "net8.0")})?");
        if (!typeof(IBleAdvertisementSourceFactory).IsAssignableFrom(type))
            throw new BleBackendLoadException(d.Kind, path,
                $"{d.FactoryTypeName} in '{path}' does not implement the loaded IBleAdvertisementSourceFactory " +
                $"(SwitchBot.Ble.Abstractions version mismatch?).");

        return (IBleAdvertisementSourceFactory)Activator.CreateInstance(type)!;
    }

    /// <summary>Selects, loads and creates the backend for the current OS.</summary>
    public static IBleAdvertisementSource Create(BleSourceOptions sourceOptions, BleBackendLoaderOptions? loaderOptions = null)
        => LoadFactory(loaderOptions).Create(sourceOptions ?? new BleSourceOptions());

    private static Assembly LoadOnce(string path)
    {
        if (Loaded.TryGetValue(path, out var a)) return a;
        lock (LoadGate)
        {
            if (Loaded.TryGetValue(path, out a)) return a;
            var alc = new BackendLoadContext(path);
            a = alc.LoadFromAssemblyPath(path);
            Loaded[path] = a;
            return a;
        }
    }

    /// <summary>Resolves the backend's private dependencies from its directory; shares the contract with the host.</summary>
    private sealed class BackendLoadContext : AssemblyLoadContext
    {
        private static readonly Assembly Contract = typeof(IBleAdvertisementSource).Assembly;
        private readonly string _dir;

        public BackendLoadContext(string mainAssemblyPath)
            : base($"SwitchBot.Ble backend ({Path.GetFileName(mainAssemblyPath)})", isCollectible: false)
        {
            _dir = Path.GetDirectoryName(mainAssemblyPath)!;
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (AssemblyName.ReferenceMatchesDefinition(assemblyName, Contract.GetName()) || assemblyName.Name == Contract.GetName().Name)
                return Contract;
            var candidate = Path.Combine(_dir, assemblyName.Name + ".dll");
            return File.Exists(candidate) ? LoadFromAssemblyPath(candidate) : null; // null → framework / default context
        }
    }
}
