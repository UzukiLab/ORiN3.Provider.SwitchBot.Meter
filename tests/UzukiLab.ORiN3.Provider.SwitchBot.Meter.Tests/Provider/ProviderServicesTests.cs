using System.Reflection;
using UzukiLab.ORiN3.Provider.SwitchBot.Meter.O3Object.Root;
using UzukiLab.ORiN3.Provider.SwitchBot.Meter.Tests.Logic;
using SwitchBot.Meter.ProviderLogic;

namespace UzukiLab.ORiN3.Provider.SwitchBot.Meter.Tests.Provider;

/// <summary>
/// The provider's services (BLE backend, adapter claims, scanner settings) are created by the root object and handed to
/// BluetoothController through ORiN3's fromParent, instead of a writable static (ORiN3.Provider.Core creates the O3
/// objects with their parameterless constructors, so constructor injection is not available).
/// Runs in the provider collection so that the in-process host has started before these tests create root objects
/// (initializing the root type before AspNetCoreInitHelper.Execute keeps the host from starting).
/// </summary>
[Collection(ProviderCollection.Name)]
public class ProviderServicesTests
{
    private static readonly Assembly ProviderAssembly = typeof(SwitchBotMeterRootObject).Assembly;

    [Fact]
    public void 既定のサービスは実機のBLEと共有のアダプター管理()
    {
        var s = new SwitchBotMeterRootObject().Services;
        Assert.Same(BluetoothScanner.DefaultSourceProvider, s.SourceProvider);
        Assert.Same(AdapterClaims.Shared, s.AdapterClaims);
        var settings = s.ScannerSettings();
        Assert.NotNull(settings.Log);
        Assert.NotNull(settings.HandlerError);
    }

    [Fact]
    public void サービスはルートごとに1回だけ作られる()
    {
        var root = new CountingRoot();
        Assert.Same(root.Services, root.Services);
        Assert.Equal(1, root.Created);
    }

    [Fact]
    public void ルートの派生クラスでサービスを差し替えられる()
    {
        var fake = new FakeServicesRoot();
        Assert.Same(FakeServicesRoot.Fake, fake.Services);
    }

    [Fact]
    public void プロバイダー本体に書き換え可能なstaticの状態が無い()
    {
        Assert.Null(ProviderAssembly.GetType("UzukiLab.ORiN3.Provider.SwitchBot.Meter.ProviderRuntime"));
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var writable = ProviderAssembly.GetTypes()
            .Where(t => !t.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false))
            .SelectMany(t => t.GetProperties(flags).Where(p => p.SetMethod is not null).Select(p => $"{t.FullName}.{p.Name}")
                .Concat(t.GetFields(flags).Where(f => !f.IsInitOnly && !f.IsLiteral && !f.Name.Contains('<')).Select(f => $"{t.FullName}.{f.Name}")))
            .ToList();
        Assert.True(writable.Count == 0, "writable static state: " + string.Join(", ", writable));
    }

    private sealed class CountingRoot : SwitchBotMeterRootObject
    {
        public int Created;

        internal override ProviderServices CreateServices()
        {
            Created++;
            return base.CreateServices();
        }
    }

    private sealed class FakeServicesRoot : SwitchBotMeterRootObject
    {
        public static readonly ProviderServices Fake = new(new FakeSourceProvider(), new AdapterClaims(isWindows: false), () => new BluetoothScannerSettings());

        internal override ProviderServices CreateServices() => Fake;
    }
}
