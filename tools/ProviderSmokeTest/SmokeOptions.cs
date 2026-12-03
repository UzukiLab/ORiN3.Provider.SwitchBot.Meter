using System.Globalization;
using SwitchBot.Core;

namespace ProviderSmokeTest;

/// <summary>Command line of ProviderSmokeTest.</summary>
internal sealed record SmokeOptions
{
    public const string DefaultProviderId = "EF3AD9B9-B20B-4FB1-B852-CCA74557F2A0";
    public const string DefaultVersion = "1.0.0-beta.2";

    public string? Mac { get; init; }
    public int Seconds { get; init; } = 120;
    public int Reads { get; init; } = 3;
    public int ReadIntervalSeconds { get; init; } = 10;
    public string Host { get; init; } = "127.0.0.1";
    public int Port { get; init; } = 7103;
    public bool Https { get; init; }
    public string ProviderId { get; init; } = DefaultProviderId;
    public string Version { get; init; } = DefaultVersion;
    /// <summary>Value sent as "@Version" (default "1.0.0"). Core 1.1.3 accepts it when the major matches and the minor is not above the
    /// provider version in .orin3providerconfig (1.0.0-beta.2). ORiN3.Provider.Config 2.0.0 also uses "1.0.0" as the default option schema version.</summary>
    public string OptionVersion { get; init; } = "1.0.0";
    public string AdapterName { get; init; } = "";
    public int StaleTimeoutSeconds { get; init; } = 300;
    public bool ShowHelp { get; init; }
    public string? Error { get; init; }

    public const string Usage = """
        ProviderSmokeTest — SwitchBot Meter ORiN3 provider hardware check

        Usage: ProviderSmokeTest [--mac AA:BB:CC:DD:EE:FF] [--seconds N] [options]

          --mac X          thermo-hygrometer MAC address. Without it the discovered devices are listed.
          --seconds N      how long to run (default 120). Windows receives only every few s to ~1 min.
          --reads N        how many times to read all Variables (default 3), spread over --seconds.
          --host H         RemoteEngine host (default 127.0.0.1)
          --port P         RemoteEngine port (default 7103)
          --https          use https for the RemoteEngine
          --version V      provider version to wake up (default 1.0.0-beta.2)
          --option-version V  value sent as "@Version" (default 1.0.0)
          --provider-id G  provider ID (default EF3AD9B9-B20B-4FB1-B852-CCA74557F2A0)
          --adapter NAME   "Adapter Name" (Linux only, e.g. hci0)
          --stale N        "Stale Timeout Seconds" (default 300)
          --help           this text
        """;

    public static SmokeOptions Parse(IReadOnlyList<string> args)
    {
        var o = new SmokeOptions();
        for (int i = 0; i < args.Count; i++)
        {
            string a = args[i];
            string? Next() => i + 1 < args.Count ? args[++i] : null;
            bool Int(string name, int min, int max, out int v)
            {
                var s = Next();
                if (s is null || !int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) || v < min || v > max)
                {
                    v = 0;
                    return false;
                }
                return true;
            }
            switch (a)
            {
                case "--help": case "-h": case "/?":
                    o = o with { ShowHelp = true };
                    break;
                case "--mac":
                    var mac = Next();
                    if (mac is null || !MacAddress.TryParse(mac, out var m)) return o with { Error = $"Invalid --mac: '{mac}'." };
                    o = o with { Mac = m.ToString() };
                    break;
                case "--seconds":
                    if (!Int(a, 1, 86400, out var sec)) return o with { Error = "--seconds needs 1..86400." };
                    o = o with { Seconds = sec };
                    break;
                case "--reads":
                    if (!Int(a, 0, 1000, out var r)) return o with { Error = "--reads needs 0..1000." };
                    o = o with { Reads = r };
                    break;
                case "--port":
                    if (!Int(a, 1, 65535, out var p)) return o with { Error = "--port needs 1..65535." };
                    o = o with { Port = p };
                    break;
                case "--stale":
                    if (!Int(a, 10, 86400, out var st)) return o with { Error = "--stale needs 10..86400." };
                    o = o with { StaleTimeoutSeconds = st };
                    break;
                case "--host":
                    var h = Next();
                    if (string.IsNullOrWhiteSpace(h)) return o with { Error = "--host needs a value." };
                    o = o with { Host = h };
                    break;
                case "--https":
                    o = o with { Https = true };
                    break;
                case "--version":
                    var v = Next();
                    if (string.IsNullOrWhiteSpace(v)) return o with { Error = "--version needs a value." };
                    o = o with { Version = v };
                    break;
                case "--option-version":
                    var ov = Next();
                    if (string.IsNullOrWhiteSpace(ov)) return o with { Error = "--option-version needs a value." };
                    o = o with { OptionVersion = ov };
                    break;
                case "--provider-id":
                    var g = Next();
                    if (!Guid.TryParse(g, out var guid)) return o with { Error = $"Invalid --provider-id: '{g}'." };
                    o = o with { ProviderId = guid.ToString().ToUpperInvariant() };
                    break;
                case "--adapter":
                    var ad = Next();
                    if (ad is null) return o with { Error = "--adapter needs a value." };
                    o = o with { AdapterName = ad };
                    break;
                default:
                    return o with { Error = $"Unknown argument '{a}'." };
            }
        }
        if (o.Reads > 0) o = o with { ReadIntervalSeconds = Math.Max(1, o.Seconds / (o.Reads + 1)) };
        return o;
    }

    public string RemoteEngineUri => $"{(Https ? "https" : "http")}://{Host}:{Port.ToString(CultureInfo.InvariantCulture)}";
}
