using Design.ORiN3.Provider.Core.V1.Telemetry;
using Grpc.Net.Client;
using Message.Client.ORiN3.Provider.V1;
using Message.Client.ORiN3.RemoteEngine.V1;

namespace ProviderSmokeTest;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var o = SmokeOptions.Parse(args);
        if (o.ShowHelp) { Console.WriteLine(SmokeOptions.Usage); return 0; }
        if (o.Error is not null)
        {
            Console.Error.WriteLine(o.Error);
            Console.Error.WriteLine(SmokeOptions.Usage);
            return 2;
        }

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

        Console.WriteLine($"RemoteEngine {o.RemoteEngineUri} に接続します…");
        using var reChannel = GrpcChannel.ForAddress(o.RemoteEngineUri);
        Design.ORiN3.RemoteEngine.V1.IRemoteEngine remoteEngine;
        try
        {
            remoteEngine = await RemoteEngine.AttachAsync(reChannel, 30000, cts.Token);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"RemoteEngine に接続できません: {SmokeRunner.Describe(ex)}");
            return 3;
        }

        Console.WriteLine($"プロバイダーを起動します (ID={o.ProviderId}, Version={o.Version})…");
        Guid processId;
        string providerUri;
        try
        {
            var wake = await remoteEngine.WakeupProviderAsync(o.ProviderId, o.Version, threadSafeMode: false,
                new[] { new ProviderEndpoint(0, "127.0.0.1", 0, Array.Empty<byte>()) },
                ORiN3LogLevel.Information,
                new TelemetryOption(true, Array.Empty<ITelemetryEndpoint>(), new Dictionary<string, string>()),
                new Dictionary<string, string>(), cts.Token);
            processId = wake.Id;
            providerUri = wake.ProviderInformation.EndPoints.First().Uri;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"プロバイダーを起動できません（インストール済みか、ID とバージョンを確認）: {SmokeRunner.Describe(ex)}");
            ((IDisposable)remoteEngine).Dispose();
            return 4;
        }
        Console.WriteLine($"プロバイダー起動: {providerUri} (process {processId})");

        int result;
        using (var channel = GrpcChannel.ForAddress(providerUri))
        {
            var root = await ORiN3RootObject.AttachAsync(channel, 30000, cts.Token);
            try
            {
                result = await new SmokeRunner(o, Console.Out).RunAsync(root, cts.Token);
            }
            finally
            {
                try { await root.ShutdownAsync(CancellationToken.None); } catch { /* the process may already be gone */ }
                root.Dispose();
            }
        }
        try { await remoteEngine.TerminateProviderAsync(processId, CancellationToken.None); } catch { /* already terminated by ShutdownAsync */ }
        ((IDisposable)remoteEngine).Dispose();
        return result;
    }
}
