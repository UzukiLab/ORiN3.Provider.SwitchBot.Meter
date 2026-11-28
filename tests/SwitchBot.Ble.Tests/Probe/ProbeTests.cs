using BleProbe;
using SwitchBot.Core;

namespace SwitchBot.Ble.Tests.Probe;

public class ProbeOptionsTests
{
    [Fact]
    public void Defaults()
    {
        var o = ProbeOptions.Parse(Array.Empty<string>());
        Assert.False(o.Active);
        Assert.Null(o.Seconds);
        Assert.Empty(o.Macs);
        Assert.Null(o.Error);
        Assert.False(o.ShowHelp);
    }

    [Fact]
    public void Raw_IsOffByDefault_AndOnWithFlag()
    {
        Assert.False(ProbeOptions.Parse(Array.Empty<string>()).Raw);
        var o = ProbeOptions.Parse(new[] { "--raw", "--seconds", "60" });
        Assert.True(o.Raw);
        Assert.Equal(60, o.Seconds);
        Assert.Null(o.Error);
    }

    [Fact]
    public void Active_Seconds_Mac()
    {
        var o = ProbeOptions.Parse(new[] { "--active", "--seconds", "30", "--mac", "e4-56-78-9a-bc-de" });
        Assert.True(o.Active);
        Assert.Equal(30, o.Seconds);
        Assert.Equal(new[] { MacAddress.Parse("E4:56:78:9A:BC:DE") }, o.Macs);
    }

    [Fact]
    public void Mac_RepeatableAndCommaSeparated_Distinct()
    {
        var o = ProbeOptions.Parse(new[] { "--mac", "C1:23:45:67:89:AB,E4:56:78:9A:BC:DE", "--mac", "c123456789ab" });
        Assert.Equal(2, o.Macs.Count);
    }

    [Fact]
    public void AdapterAndVerbose()
    {
        var o = ProbeOptions.Parse(new[] { "--adapter", "hci1", "--verbose" });
        Assert.Equal("hci1", o.Adapter);
        Assert.True(o.Verbose);
    }

    [Theory]
    [InlineData("--seconds")]
    [InlineData("--seconds abc")]
    [InlineData("--seconds 0")]
    [InlineData("--mac")]
    [InlineData("--mac nope")]
    [InlineData("--adapter")]
    [InlineData("--bogus")]
    public void Invalid_ReportsError(string commandLine)
        => Assert.False(string.IsNullOrEmpty(ProbeOptions.Parse(commandLine.Split(' ')).Error));

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    [InlineData("/?")]
    public void Help(string arg) => Assert.True(ProbeOptions.Parse(new[] { arg }).ShowHelp);

    [Fact]
    public void Usage_MentionsAllOptions()
    {
        foreach (var opt in new[] { "--active", "--seconds", "--mac", "--adapter", "--verbose" })
            Assert.Contains(opt, ProbeOptions.Usage);
    }
}

public class ProbeTableTests
{
    private static readonly DateTime Now = new(2026, 11, 25, 12, 0, 10, DateTimeKind.Utc);

    private static MeterSnapshot Alive() => new(
        MacAddress.Parse("E4:56:78:9A:BC:DE"), true, Now.AddSeconds(-2), 12.6, 75, 8.33, 2.72, 0.37, 8.17, -61,
        96, Now.AddSeconds(-5), "IndoorOutdoorThermoHygrometer", Now.AddSeconds(-5), 300, Now);

    private static MeterSnapshot Stale() => new(
        MacAddress.Parse("C1:23:45:67:89:AB"), false, Now.AddSeconds(-400), null, null, null, null, null, null, null,
        null, null, null, null, 300, Now);

    [Fact]
    public void Row_ShowsAllValues()
    {
        var text = ProbeTable.Render(new[] { Alive() }, Now);

        Assert.Contains("E4:56:78:9A:BC:DE", text);
        Assert.Contains("IndoorOutdoorThermoHygrometer", text);
        Assert.Contains("12.6", text);
        Assert.Contains("75", text);
        Assert.Contains("8.3", text);   // dew point
        Assert.Contains("2.72", text);  // saturation deficit g/m3
        Assert.Contains("-61", text);
        Assert.Contains("96", text);
        Assert.Contains("yes", text);
        Assert.Contains("2s", text);    // age of last reception
    }

    [Fact]
    public void Stale_ShowsDashes_AndNo()
    {
        var line = ProbeTable.Render(new[] { Stale() }, Now).Split('\n').Single(l => l.Contains("C1:23:45:67:89:AB"));
        Assert.Contains(" no", line);
        Assert.Contains("-", line);
        Assert.Contains("400s", line);
    }

    [Fact]
    public void NeverReceived_ShowsDashAge()
    {
        var s = Stale() with { LastReceivedUtc = null };
        var line = ProbeTable.Render(new[] { s }, Now).Split('\n').Single(l => l.Contains("C1:23:45:67:89:AB"));
        Assert.EndsWith("-", line.TrimEnd());
    }

    [Fact]
    public void Empty_SaysWaiting()
        => Assert.Contains("waiting", ProbeTable.Render(Array.Empty<MeterSnapshot>(), Now));

    [Fact]
    public void Header_HasColumnNames()
    {
        var header = ProbeTable.Render(new[] { Alive() }, Now).Split('\n')[0];
        foreach (var c in new[] { "MAC", "Model", "Temp", "Hum", "DewPt", "SatDef", "RSSI", "Batt", "Alive", "Last" })
            Assert.Contains(c, header);
    }

    [Fact]
    public void Numbers_UseInvariantCulture()
    {
        var prev = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            Assert.Contains("12.6", ProbeTable.Render(new[] { Alive() }, Now));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = prev; }
    }
}
