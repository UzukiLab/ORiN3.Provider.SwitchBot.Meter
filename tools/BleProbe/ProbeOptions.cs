using SwitchBot.Core;

namespace BleProbe;

/// <summary>Command line of BleProbe (pure parsing).</summary>
internal sealed class ProbeOptions
{
    public const string Usage = """
        BleProbe - SwitchBot Meter BLE receiver check

        Usage: BleProbe [--active] [--seconds N] [--mac AA:BB:CC:DD:EE:FF[,...]] [--adapter hci0] [--verbose] [--raw]

          --active        Scan actively all the time (Windows; Linux/BlueZ is always active).
                          Default on Windows: passive, with a 30 s active burst at start and every 3600 s.
          --seconds N     Stop after N seconds (default: until Ctrl+C).
          --mac LIST      Show only these meters (repeatable, comma separated; ':' '-' or no separator).
                          Default: every SwitchBot meter that is heard is shown.
          --adapter NAME  Linux: Bluetooth adapter name (default: first adapter).
          --verbose       Print backend diagnostics to stderr.
          --raw           Print every SwitchBot packet (hex) and how it was classified (accepted / reject reason).
          --help          This text.
        """;

    public bool Active { get; private set; }
    public int? Seconds { get; private set; }
    public List<MacAddress> Macs { get; } = new();
    public string? Adapter { get; private set; }
    public bool Verbose { get; private set; }
    public bool Raw { get; private set; }
    public bool ShowHelp { get; private set; }
    public string? Error { get; private set; }

    public static ProbeOptions Parse(IReadOnlyList<string> args)
    {
        var o = new ProbeOptions();
        for (int i = 0; i < args.Count && o.Error is null; i++)
        {
            string a = args[i];
            switch (a)
            {
                case "--active": o.Active = true; break;
                case "--verbose": o.Verbose = true; break;
                case "--raw": o.Raw = true; break;
                case "--help" or "-h" or "/?": o.ShowHelp = true; break;
                case "--seconds":
                    if (i + 1 >= args.Count || !int.TryParse(args[++i], out var n) || n <= 0) o.Error = "--seconds needs a positive integer.";
                    else o.Seconds = n;
                    break;
                case "--mac":
                    if (i + 1 >= args.Count) { o.Error = "--mac needs a MAC address."; break; }
                    foreach (var part in args[++i].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        if (!MacAddress.TryParse(part, out var mac)) { o.Error = $"Invalid MAC address: '{part}'."; break; }
                        if (!o.Macs.Contains(mac)) o.Macs.Add(mac);
                    }
                    break;
                case "--adapter":
                    if (i + 1 >= args.Count) o.Error = "--adapter needs a name (e.g. hci0).";
                    else o.Adapter = args[++i];
                    break;
                default:
                    o.Error = $"Unknown option: '{a}'.";
                    break;
            }
        }
        return o;
    }
}
