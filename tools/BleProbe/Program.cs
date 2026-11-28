using System.Globalization;
using SwitchBot.Ble;
using SwitchBot.Ble.Loader;
using SwitchBot.Core;

namespace BleProbe;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var opt = ProbeOptions.Parse(args);
        if (opt.ShowHelp) { Console.WriteLine(ProbeOptions.Usage); return 0; }
        if (opt.Error is not null)
        {
            Console.Error.WriteLine(opt.Error);
            Console.Error.WriteLine(ProbeOptions.Usage);
            return 2;
        }

        IBleAdvertisementSource source;
        try
        {
            source = BleBackendLoader.Create(new BleSourceOptions
            {
                AdapterName = opt.Adapter,
                Log = (msg, isError) => { if (isError || opt.Verbose) Console.Error.WriteLine($"[{DateTime.Now:HH:mm:ss}] {msg}"); },
            });
        }
        catch (Exception ex) when (ex is PlatformNotSupportedException or BleBackendLoadException)
        {
            Console.Error.WriteLine(ex.Message);
            return 3;
        }

        var registry = new MeterRegistry(new MeterRegistryOptions { HandlerError = ex => Console.Error.WriteLine(ex) });
        if (opt.Macs.Count > 0)
        {
            foreach (var mac in opt.Macs) registry.Register(mac);
        }
        else
        {
            // Show every meter heard: register discovered ones (registration moves them out of the discovery list).
            registry.DiscoveryChanged += (_, e) =>
            {
                if (e.Kind == DiscoveryChangeKind.Added && !registry.IsRegistered(e.Meter.Mac)) registry.Register(e.Meter.Mac);
            };
        }

        if (opt.Raw)
        {
            source.AdvertisementReceived += (_, a) =>
            {
                if (!MeterAdvertisementParser.TryGetSwitchBotPayloads(a, out var m, out var sv)) return;
                Console.WriteLine(FormattableString.Invariant(
                    $"RAW {DateTime.Now:HH:mm:ss.fff} {a.AddressText} rssi={a.Rssi} rsp={(a.IsScanResponse ? 1 : 0)} mode={a.ScanMode} mfg={(m is null ? "-" : Convert.ToHexString(m))} svc={(sv is null ? "-" : Convert.ToHexString(sv))}"));
            };
            registry.AdvertisementObserved += (_, e) =>
                Console.WriteLine(FormattableString.Invariant(
                    $"OBS {e.TimeUtc.ToLocalTime():HH:mm:ss.fff} {e.Mac} reg={(e.IsRegistered ? 1 : 0)} err={e.ManufacturerError?.ToString() ?? "-"} reject={e.Reject} temp={e.Reading?.ToString() ?? "-"} svc={e.Service?.ToString() ?? "-"}"));
        }

        string adapterInfo = "starting";
        source.AdapterStateChanged += (_, e) => adapterInfo = $"{e.State} ({e.Reason})";

        await using var coordinator = new MeterScanCoordinator(source, registry, new MeterScanCoordinatorOptions { AlwaysActive = opt.Active });
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
        if (opt.Seconds is int s) cts.CancelAfter(TimeSpan.FromSeconds(s));

        var started = DateTime.UtcNow;
        try
        {
            await coordinator.StartAsync(cts.Token);
            while (!cts.IsCancellationRequested)
            {
                if (!opt.Raw) Draw(source, registry, adapterInfo, started, opt, clear: !Console.IsOutputRedirected);
                try { await Task.Delay(TimeSpan.FromSeconds(2), cts.Token); } catch (OperationCanceledException) { }
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            // Draw the final table before stopping: StopAsync marks every meter not alive (review D4).
            Console.WriteLine();
            Console.WriteLine("Final:");
            Draw(source, registry, adapterInfo, started, opt, clear: false);
            await coordinator.StopAsync();
            await source.DisposeAsync();
        }

        return 0;
    }

    private static void Draw(IBleAdvertisementSource source, MeterRegistry registry, string adapterInfo, DateTime started, ProbeOptions opt, bool clear)
    {
        var now = DateTime.UtcNow;
        if (clear) Console.Write("\u001b[H\u001b[2J");
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"BleProbe  backend={source.BackendName}  mode={source.CurrentMode}{(opt.Active ? " (--active)" : "")}  adapter={adapterInfo}  elapsed={(int)(now - started).TotalSeconds}s  {DateTime.Now:yyyy-MM-dd HH:mm:ss}"));
        Console.Write(ProbeTable.Render(registry.GetAllSnapshots(), now));
        if (!clear) Console.WriteLine();
    }
}
