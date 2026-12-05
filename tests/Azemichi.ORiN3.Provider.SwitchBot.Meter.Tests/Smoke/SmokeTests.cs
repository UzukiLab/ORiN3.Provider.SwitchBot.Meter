using Azemichi.ORiN3.Provider.SwitchBot.Meter.Tests.Logic;
using Azemichi.ORiN3.Provider.SwitchBot.Meter.Tests.Provider;
using ProviderSmokeTest;
using SwitchBot.Ble;

namespace Azemichi.ORiN3.Provider.SwitchBot.Meter.Tests.Smoke;

/// <summary>機能: ProviderSmokeTest の引数</summary>
public class SmokeOptionsTests
{
    [Fact]
    public void OptionVersion_既定は1_0_0_プロバイダー版は1_0_0_beta_1()
    {
        // Core 1.1.3 は "@Version" を構成ファイルの version（1.0.0-beta.2）と照合し、1.0.0 なら通る（2026-11-26 結合テストで確認）
        var o = SmokeOptions.Parse(Array.Empty<string>());
        Assert.Equal("1.0.0", o.OptionVersion);
        Assert.Equal("1.0.0-beta.2", o.Version);
        Assert.Equal("1.0.0", SmokeOptions.Parse(new[] { "--option-version", "1.0.0" }).OptionVersion);
        var o2 = SmokeOptions.Parse(new[] { "--option-version", "0.1.0", "--version", "0.1.0" });
        Assert.Equal("0.1.0", o2.OptionVersion);
        Assert.Null(o2.Error);
        Assert.NotNull(SmokeOptions.Parse(new[] { "--option-version" }).Error);
    }

    [Fact]
    public void typeName_の名前空間とアセンブリ名は本体と一致()
    {
        var asm = typeof(Meter.O3Object.Controller.BluetoothController).Assembly.GetName().Name;
        Assert.Equal("Azemichi.ORiN3.Provider.SwitchBot.Meter", asm);
        Assert.Equal(SmokeRunner.Asm, asm);
        Assert.Equal(SmokeRunner.Ns, asm + ".O3Object");
        Assert.Equal(ProviderHost.Asm, asm);
        Assert.Equal(ProviderHost.Ns, asm + ".O3Object");
    }

    [Fact]
    public void 既定値()
    {
        var o = SmokeOptions.Parse(Array.Empty<string>());
        Assert.Null(o.Mac);
        Assert.Equal(120, o.Seconds);
        Assert.Equal("http://127.0.0.1:7103", o.RemoteEngineUri);
        Assert.Equal("EF3AD9B9-B20B-4FB1-B852-CCA74557F2A0", o.ProviderId);
        Assert.Equal("1.0.0-beta.2", o.Version);
        Assert.Null(o.Error);
    }

    [Fact]
    public void MAC_と秒数_MAC_は正規化()
    {
        var o = SmokeOptions.Parse(new[] { "--mac", "c1-23-45-67-89-ab", "--seconds", "90", "--reads", "2" });
        Assert.Equal("C1:23:45:67:89:AB", o.Mac);
        Assert.Equal(90, o.Seconds);
        Assert.Equal(2, o.Reads);
        Assert.Equal(30, o.ReadIntervalSeconds);
    }

    [Fact]
    public void その他の指定()
    {
        var o = SmokeOptions.Parse(new[] { "--host", "192.168.0.5", "--port", "7200", "--https", "--version", "0.2.0", "--adapter", "hci1", "--stale", "60",
            "--provider-id", "11111111-2222-3333-4444-5555aaaabbbb" });
        Assert.Equal("https://192.168.0.5:7200", o.RemoteEngineUri);
        Assert.Equal("0.2.0", o.Version);
        Assert.Equal("hci1", o.AdapterName);
        Assert.Equal(60, o.StaleTimeoutSeconds);
        Assert.Equal("11111111-2222-3333-4444-5555AAAABBBB", o.ProviderId);
    }

    [Theory]
    [InlineData("--mac", "C1:23:45:67:89")]
    [InlineData("--seconds", "0")]
    [InlineData("--seconds", "x")]
    [InlineData("--port", "70000")]
    [InlineData("--provider-id", "nope")]
    [InlineData("--bogus", "1")]
    public void 不正な引数はエラー(string key, string value) => Assert.NotNull(SmokeOptions.Parse(new[] { key, value }).Error);

    [Fact]
    public void 値の無い引数はエラー() => Assert.NotNull(SmokeOptions.Parse(new[] { "--mac" }).Error);

    [Fact]
    public void ヘルプ() => Assert.True(SmokeOptions.Parse(new[] { "--help" }).ShowHelp);
}

/// <summary>機能: ProviderSmokeTest の表示</summary>
public class SmokeFormatTests
{
    [Fact]
    public void 値の表示()
    {
        Assert.Equal("null", SmokeFormat.Value(null));
        Assert.Equal("13.1", SmokeFormat.Value(13.1));
        Assert.Equal("true", SmokeFormat.Value(true));
        Assert.Equal("-61", SmokeFormat.Value(-61));
        Assert.Equal("\"Meter\"", SmokeFormat.Value("Meter"));
        Assert.Equal("{A=1, B=null}", SmokeFormat.Value(new Dictionary<string, object?> { ["A"] = 1, ["B"] = null }));
        Assert.Equal("[{A=1}]", SmokeFormat.Value(new object[] { new Dictionary<string, object?> { ["A"] = 1 } }));
        Assert.Contains("Kind=Utc", SmokeFormat.Value(new DateTime(2026, 11, 25, 1, 2, 3, DateTimeKind.Utc)));
        Assert.Contains("UTC 01:02:03", SmokeFormat.Value(new DateTime(2026, 11, 25, 1, 2, 3, DateTimeKind.Utc)));
    }

    [Fact]
    public void 状態ビットの表示()
    {
        Assert.Equal("0x3 (alive, scanning)", SmokeFormat.Status(0x3, bluetooth: true));
        Assert.Equal("0x10001 (alive, ADAPTER-ERROR)", SmokeFormat.Status(0x10001, bluetooth: true));
        Assert.Equal("0x10003 (alive, receiving, meter-alive)", SmokeFormat.Status(0x10003, bluetooth: false));
    }
}

/// <summary>機能: ProviderSmokeTest の手順を、テスト内で起動した本物のプロバイダー（フェイク BLE）に対して実行する</summary>
[Collection(ProviderCollection.Name)]
public class SmokeRunnerE2ETests
{
    private readonly ProviderHost _host;

    public SmokeRunnerE2ETests(ProviderHost host) { _host = host; }

    private static async Task EmitWhileAsync(ProviderHost host, string adapter, Func<BleAdvertisement> adv, Task until)
    {
        while (!until.IsCompleted)
        {
            var src = host.Sources.Created.LastOrDefault(s => s.Options.AdapterName == adapter && s.IsRunning);
            // Build the advertisement only when a source is running: adv() may be stateful (the first call sends the
            // scan response), and calling it before the controller has started would drop that advertisement.
            if (src is not null) src.Emit(adv());
            await Task.Delay(100);
        }
    }

    [Fact]
    public async Task MAC_指定_値と_Event_を表示して後片付け()
    {
        var adapter = _host.NextAdapter();
        var o = SmokeOptions.Parse(new[] { "--mac", "C1:23:45:67:89:AB", "--seconds", "3", "--reads", "2", "--adapter", adapter });
        var w = new StringWriter();
        var runner = new SmokeRunner(o, w);
        var run = runner.RunAsync(_host.Root, CancellationToken.None);
        var n = 0;
        await EmitWhileAsync(_host, adapter, () =>
            // a scan response (model, battery) now and then, like a real meter during active scans
            n++ % 10 == 0 ? Adv.ScanResponse(Adv.T1, 'T', 96) : Adv.Measurement(Adv.T1, 21.3, 55, rssi: -58), run);
        var output = w.ToString();
        Assert.Equal(0, await run);
        Assert.True(runner.MeasurementCount > 0, output);
        Assert.True(runner.AliveChangeCount >= 1, output);
        Assert.Contains("Temperature        = 21.3", output);
        Assert.Contains("IsAlive            = true", output);
        Assert.Contains("Model              = \"Meter\"", output);
        Assert.Contains("[Event] MeasurementReceived", output);
        Assert.Contains("結果: OK", output);
        // cleaned up: the adapter can be claimed again
        var bt = await _host.Root.CreateControllerAsync("after-smoke", ProviderHost.Type("Controller", "BluetoothController"),
            ProviderHost.Opt($"\"Adapter Name\":\"{adapter}\""));
        await bt.DeleteAsync();
    }

    [Fact]
    public async Task MAC_無し_DiscoveredDevices_を表示()
    {
        var adapter = _host.NextAdapter();
        var o = SmokeOptions.Parse(new[] { "--seconds", "2", "--adapter", adapter });
        var w = new StringWriter();
        var runner = new SmokeRunner(o, w);
        var run = runner.RunAsync(_host.Root, CancellationToken.None);
        await EmitWhileAsync(_host, adapter, () => Adv.Measurement(Adv.W1, 12.6, 75, rssi: -72, length: 12), run);
        var output = w.ToString();
        Assert.Equal(0, await run);
        Assert.Contains("MacAddress=\"E4:56:78:9A:BC:DE\"", output);
        Assert.Equal(1, runner.UnknownDeviceCount);
    }

    [Fact]
    public async Task 受信が無ければ_NG()
    {
        var o = SmokeOptions.Parse(new[] { "--mac", "C1:23:45:67:89:AB", "--seconds", "1", "--reads", "1", "--adapter", _host.NextAdapter() });
        var w = new StringWriter();
        Assert.Equal(1, await new SmokeRunner(o, w).RunAsync(_host.Root, CancellationToken.None));
        Assert.Contains("MeasurementReceived が 1 回も届きませんでした", w.ToString());
        Assert.Contains("Temperature        = null", w.ToString());
    }

    [Fact]
    public async Task アダプター異常は_ResultCode_付きで表示して_NG()
    {
        _host.Sources.Factory = opt => new FakeSource(opt) { StateOnStart = BleAdapterState.Unavailable, ReasonOnStart = "Powered=false" };
        try
        {
            var o = SmokeOptions.Parse(new[] { "--seconds", "1", "--adapter", _host.NextAdapter() });
            var w = new StringWriter();
            Assert.Equal(1, await new SmokeRunner(o, w).RunAsync(_host.Root, CancellationToken.None));
            Assert.Contains("ResultCode=0x10100200", w.ToString());
        }
        finally { _host.Sources.Factory = null; }
    }

    [Fact]
    public async Task キャンセルで中断しても後片付けする()
    {
        var adapter = _host.NextAdapter();
        var o = SmokeOptions.Parse(new[] { "--seconds", "60", "--adapter", adapter });
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        var w = new StringWriter();
        Assert.Equal(0, await new SmokeRunner(o, w).RunAsync(_host.Root, cts.Token));
        Assert.Contains("中断しました", w.ToString());
        var bt = await _host.Root.CreateControllerAsync("after-cancel", ProviderHost.Type("Controller", "BluetoothController"),
            ProviderHost.Opt($"\"Adapter Name\":\"{adapter}\""));
        await bt.DeleteAsync();
    }
}
