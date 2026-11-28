using System.Diagnostics;

namespace SwitchBot.Ble.Tests.Linux;

/// <summary>Skips when dbus-daemon is not installed (e.g. on Windows).</summary>
public sealed class DBusFactAttribute : FactAttribute
{
    public DBusFactAttribute()
    {
        if (PrivateDBus.DaemonPath is null) Skip = "dbus-daemon is not available; D-Bus integration test skipped.";
    }
}

/// <summary>A throw-away dbus-daemon (session-type bus in a temp dir) for integration tests.</summary>
internal sealed class PrivateDBus : IDisposable
{
    public static readonly string? DaemonPath = new[] { "/usr/bin/dbus-daemon", "/bin/dbus-daemon" }.FirstOrDefault(File.Exists);

    private readonly Process _process;
    private readonly string _dir;

    public PrivateDBus()
    {
        _dir = Directory.CreateTempSubdirectory("sbdbus").FullName;
        var config = Path.Combine(_dir, "bus.conf");
        File.WriteAllText(config, $"""
            <!DOCTYPE busconfig PUBLIC "-//freedesktop//DTD D-Bus Bus Configuration 1.0//EN" "http://www.freedesktop.org/standards/dbus/1.0/busconfig.dtd">
            <busconfig>
              <type>session</type>
              <listen>unix:dir={_dir}</listen>
              <auth>EXTERNAL</auth>
              <policy context="default">
                <allow send_destination="*" eavesdrop="true"/>
                <allow eavesdrop="true"/>
                <allow own="*"/>
              </policy>
            </busconfig>
            """);
        _process = Process.Start(new ProcessStartInfo(DaemonPath!, $"--config-file={config} --print-address=1 --nofork")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        })!;
        var line = _process.StandardOutput.ReadLine();
        if (string.IsNullOrWhiteSpace(line)) throw new InvalidOperationException("dbus-daemon did not print an address: " + _process.StandardError.ReadToEnd());
        Address = line.Trim();
    }

    public string Address { get; }

    public void Dispose()
    {
        try { if (!_process.HasExited) _process.Kill(); } catch { }
        _process.Dispose();
        try { Directory.Delete(_dir, true); } catch { }
    }
}
