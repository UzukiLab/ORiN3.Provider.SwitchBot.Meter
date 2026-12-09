using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Design.ORiN3.Provider.V1;
using Grpc.Net.Client;
using Message.Client.ORiN3.Provider;
using Message.Client.ORiN3.Provider.V1;
using Microsoft.AspNetCore.Builder;
using ORiN3.Provider.Core.AspNetCore;
using UzukiLab.ORiN3.Provider.SwitchBot.Meter.O3Object.Root;
using UzukiLab.ORiN3.Provider.SwitchBot.Meter.Tests.Logic;
using SwitchBot.Meter.ProviderLogic;

namespace UzukiLab.ORiN3.Provider.SwitchBot.Meter.Tests.Provider;

/// <summary>
/// Runs the real provider (AspNetCoreInitHelper + Kestrel gRPC, exactly like Program.cs) in the test process and
/// attaches the official C# client (Message.Client.ORiN3.Provider) to it. The BLE backend is replaced by
/// <see cref="FakeSourceProvider"/> through <see cref="TestRootObject"/>. One host per test run.
/// </summary>
public sealed class ProviderHost : IAsyncLifetime
{
    public const string Version = "1.0.0"; // "@Version"（ORiN3 の option の版）。パッケージ版は 1.0.0-beta.3
    public const string Ns = "UzukiLab.ORiN3.Provider.SwitchBot.Meter.O3Object";
    public const string Asm = "UzukiLab.ORiN3.Provider.SwitchBot.Meter";

    private GrpcChannel? _channel;
    private Thread? _thread;
    private int _adapterSeq;

    public FakeSourceProvider Sources { get; } = new();
    public IRootObject Root { get; private set; } = null!;
    public string Uri { get; private set; } = "";

    public static string Type(string kind, string cls) => $"{Ns}.{kind}.{cls}, {Asm}";

    public static string Opt(string extra = "") => extra.Length == 0 ? $"{{\"@Version\":\"{Version}\"}}" : $"{{\"@Version\":\"{Version}\",{extra}}}";

    /// <summary>Unique adapter name per test, so that the one-controller-per-adapter rule does not couple tests.</summary>
    public string NextAdapter() => $"hci-test-{Interlocked.Increment(ref _adapterSeq)}";

    public async Task InitializeAsync()
    {
        TestProviderServices.Current = new ProviderServices(
            Sources, AdapterClaims.Shared, () => new BluetoothScannerSettings { TickInterval = TimeSpan.FromMilliseconds(100) });

        int port = FreePort();
        var arg = JsonSerializer.Serialize(new
        {
            userDefinedId = Guid.NewGuid().ToString(),
            threadSafeMode = false,
            endpoints = new[] { new { protocolType = 0, host = "127.0.0.1", port } },
            pipeName = "",
            startupHandshakeInformation = new { enableHandshake = false, startupFinishedEventName = "", startupFinishedResponseEventName = "" },
            logLevel = 3,
            configFile = Path.Combine(AppContext.BaseDirectory, ".orin3providerconfig"),
        });
        _thread = new Thread(() =>
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory, Args = Array.Empty<string>() });
            new AspNetCoreInitHelper<TestRootObject>().Execute(new[] { "-t", arg }, builder);
        }) { IsBackground = true, Name = "provider-host" };
        _thread.Start();

        Uri = $"http://127.0.0.1:{port}";
        _channel = GrpcChannel.ForAddress(Uri);
        Exception? last = null;
        for (int i = 0; i < 100; i++)
        {
            try
            {
                Root = await ORiN3RootObject.AttachAsync(_channel, 10000);
                return;
            }
            catch (Exception ex)
            {
                last = ex;
                await Task.Delay(200);
            }
        }
        throw new InvalidOperationException("The provider did not start.", last);
    }

    public async Task DisposeAsync()
    {
        try { await Root.ShutdownAsync(); } catch { /* best effort */ }
        Root.Dispose();
        _thread?.Join(TimeSpan.FromSeconds(10));
        _channel?.Dispose();
    }

    public async Task<IController> CreateBluetoothAsync(string? extra = null)
    {
        var adapter = NextAdapter();
        var options = extra is null ? $"\"Adapter Name\":\"{adapter}\"" : $"\"Adapter Name\":\"{adapter}\",{extra}";
        return await Root.CreateControllerAsync("bt-" + adapter, Type("Controller", "BluetoothController"), Opt(options));
    }

    public async Task<IController> CreateMeterAsync(IController bluetooth, string mac = "C1:23:45:67:89:AB", string? extra = null)
    {
        var options = extra is null ? $"\"MAC Address\":\"{mac}\"" : $"\"MAC Address\":\"{mac}\",{extra}";
        return await bluetooth.CreateControllerAsync("meter-" + mac, Type("Controller", "ThermoHygrometerController"), Opt(options));
    }

    /// <summary>The fake backend created by the latest ConnectAsync of a BluetoothController with this adapter.</summary>
    public FakeSource SourceOf(string adapter) => Sources.Created.Last(s => s.Options.AdapterName == adapter);

    public static int ResultCodeOf(Exception ex)
        => ex is ProviderClientException p ? (int)p.ResultCode : throw new Xunit.Sdk.XunitException($"Not a ProviderClientException: {ex}");

    public static async Task<int> CodeAsync(Func<Task> action)
    {
        var ex = await Assert.ThrowsAnyAsync<Exception>(action);
        return ResultCodeOf(ex);
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }
}

/// <summary>The provider's root with the license / authority check off, for the in-process test host only
/// (the public sample GeoLibrary.ORiN3.Provider sets LicenseCheckEnabled = false in the same way).</summary>
public class TestRootObject : SwitchBotMeterRootObject
{
    static TestRootObject()
    {
        LicenseCheckEnabled = false;
        AuthorityCheckEnabled = false;
    }

    internal override ProviderServices CreateServices() => TestProviderServices.Current ?? base.CreateServices();
}

/// <summary>
/// Services for <see cref="TestRootObject"/>, set by <see cref="ProviderHost"/> before the host starts
/// (ORiN3.Provider.Core creates the root itself). Kept outside TestRootObject on purpose: touching TestRootObject
/// before AspNetCoreInitHelper.Execute runs its static constructor too early and the provider does not start.
/// The static stays on the test side; the provider itself has none.
/// </summary>
internal static class TestProviderServices
{
    public static ProviderServices? Current { get; set; }
}

[CollectionDefinition(Name)]
public sealed class ProviderCollection : ICollectionFixture<ProviderHost>
{
    public const string Name = "provider";
}

/// <summary>Polls until a condition holds (events and state arrive asynchronously over gRPC).</summary>
internal static class Eventually
{
    public static async Task TrueAsync(Func<bool> condition, int timeoutMs = 5000)
    {
        var until = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow > until) throw new Xunit.Sdk.XunitException("Condition not met in time.");
            await Task.Delay(20);
        }
    }
}
