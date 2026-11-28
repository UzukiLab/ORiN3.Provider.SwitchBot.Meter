using System.Diagnostics;
using Design.ORiN3.Provider.V1;

namespace ProviderSmokeTest;

/// <summary>
/// The check sequence on an attached provider root (independent of how the provider was started, so it is also
/// run by the E2E test against an in-process provider): BluetoothController → Connect → (with --mac)
/// ThermoHygrometerController → Connect → Variables/Events → read and print for --seconds → delete everything.
/// Returns 0 on success, 1 when something failed (details are printed).
/// </summary>
internal sealed class SmokeRunner
{
    public const string Ns = "Azemichi.ORiN3.Provider.SwitchBot.Meter.O3Object";
    public const string Asm = "Azemichi.ORiN3.Provider.SwitchBot.Meter";

    private readonly SmokeOptions _o;
    private readonly TextWriter _w;
    private readonly object _writeLock = new();
    private int _measurements;
    private int _aliveChanges;
    private int _unknown;

    public SmokeRunner(SmokeOptions options, TextWriter writer)
    {
        _o = options;
        _w = writer;
    }

    public int MeasurementCount => _measurements;
    public int AliveChangeCount => _aliveChanges;
    public int UnknownDeviceCount => _unknown;

    public static string Type(string kind, string cls) => $"{Ns}.{kind}.{cls}, {Asm}";

    private string Opt(string extra = "") => extra.Length == 0 ? $"{{\"@Version\":\"{_o.OptionVersion}\"}}" : $"{{\"@Version\":\"{_o.OptionVersion}\",{extra}}}";

    private static string Json(string s) => System.Text.Json.JsonSerializer.Serialize(s);

    public async Task<int> RunAsync(IRootObject root, CancellationToken token)
    {
        IController? bt = null;
        int result = 0;
        try
        {
            Line($"BluetoothController を作成 (Adapter Name=\"{_o.AdapterName}\")");
            bt = await root.CreateControllerAsync("SmokeBluetooth", Type("Controller", "BluetoothController"),
                Opt($"\"Adapter Name\":{Json(_o.AdapterName)}"), token);
            var discovered = await bt.CreateVariableAsync<object>("DiscoveredDevices", Type("Variable", "DiscoveredDevicesVariable"), Opt(), token);
            var statuses = await bt.CreateVariableAsync<object>("DeviceStatuses", Type("Variable", "DeviceStatusesVariable"), Opt(), token);
            var unknown = await bt.CreateEventAsync("UnknownDeviceDetected", Type("Event", "UnknownDeviceDetectedEvent"), Opt(), token);
            unknown.Subscribe(n => { Interlocked.Increment(ref _unknown); Line($"[Event] UnknownDeviceDetected {SmokeFormat.Dictionary(n)}"); });

            Line("BluetoothController.ConnectAsync（スキャン開始）");
            await bt.ConnectAsync(token);
            Line($"BluetoothController status = {SmokeFormat.Status(await bt.GetStatusAsync(token), bluetooth: true)}");

            if (_o.Mac is null)
            {
                await ListDiscoveredAsync(bt, discovered, token);
            }
            else
            {
                result = await CheckMeterAsync(bt, statuses, token);
            }
        }
        catch (OperationCanceledException)
        {
            Line("中断しました。");
        }
        catch (Exception ex)
        {
            Line($"失敗: {Describe(ex)}");
            result = 1;
        }
        finally
        {
            if (bt is not null)
            {
                try
                {
                    Line("後片付け: BluetoothController を削除（配下の温湿度計・Variable・Event も削除、スキャン停止）");
                    await bt.DeleteAsync(CancellationToken.None);
                }
                catch (Exception ex)
                {
                    Line($"後片付けに失敗: {Describe(ex)}");
                    result = 1;
                }
            }
        }
        Line($"結果: {(result == 0 ? "OK" : "NG")}  MeasurementReceived={_measurements} AliveChanged={_aliveChanges} UnknownDeviceDetected={_unknown}");
        return result;
    }

    private async Task ListDiscoveredAsync(IController bt, IVariable<object> discovered, CancellationToken token)
    {
        Line($"--mac が無いので、{_o.Seconds} 秒間 DiscoveredDevices を表示します（Windows では受信まで最大 1 分程度かかります）。");
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(_o.Seconds))
        {
            await Delay(TimeSpan.FromSeconds(Math.Min(10, Math.Max(1, _o.Seconds - sw.Elapsed.TotalSeconds))), token);
            var list = (await discovered.GetValueAsync(token)) as object[] ?? Array.Empty<object>();
            Line($"DiscoveredDevices ({list.Length} 台) status={SmokeFormat.Status(await bt.GetStatusAsync(token), true)}");
            foreach (var e in list) Line("  " + SmokeFormat.Value(e));
        }
    }

    private async Task<int> CheckMeterAsync(IController bt, IVariable<object> statuses, CancellationToken token)
    {
        Line($"ThermoHygrometerController を作成 (MAC Address={_o.Mac}, Stale Timeout Seconds={_o.StaleTimeoutSeconds})");
        var meter = await bt.CreateControllerAsync("SmokeMeter", Type("Controller", "ThermoHygrometerController"),
            Opt($"\"MAC Address\":{Json(_o.Mac!)},\"Stale Timeout Seconds\":{_o.StaleTimeoutSeconds}"), token);

        var vars = new List<(string Name, Func<Task<object?>> Read)>();
        async Task Add<T>(string cls)
        {
            var v = await meter.CreateVariableAsync<T>(cls.Replace("Variable", ""), Type("Variable", cls), Opt(), token);
            vars.Add((cls.Replace("Variable", ""), async () => await v.GetValueAsync(token)));
        }
        await Add<double?>("TemperatureVariable");
        await Add<double?>("HumidityVariable");
        await Add<double?>("DewPointVariable");
        await Add<double?>("SaturationDeficitVariable");
        await Add<double?>("AbsoluteHumidityVariable");
        await Add<int?>("RssiVariable");
        await Add<DateTime?>("LastReceivedVariable");
        await Add<bool>("IsAliveVariable");
        await Add<int?>("BatteryVariable");
        await Add<string>("ModelVariable");
        await Add<object>("SnapshotVariable");

        var received = await meter.CreateEventAsync("MeasurementReceived", Type("Event", "MeasurementReceivedEvent"), Opt(), token);
        var alive = await meter.CreateEventAsync("AliveChanged", Type("Event", "AliveChangedEvent"), Opt(), token);
        received.Subscribe(n => { Interlocked.Increment(ref _measurements); Line($"[Event] MeasurementReceived {SmokeFormat.Dictionary(n)}"); });
        alive.Subscribe(n => { Interlocked.Increment(ref _aliveChanges); Line($"[Event] AliveChanged {SmokeFormat.Dictionary(n)}"); });

        Line("ThermoHygrometerController.ConnectAsync（受信開始）");
        await meter.ConnectAsync(token);

        var sw = Stopwatch.StartNew();
        for (int i = 1; i <= _o.Reads; i++)
        {
            await Delay(TimeSpan.FromSeconds(_o.ReadIntervalSeconds), token);
            Line($"--- Variable の読み取り {i}/{_o.Reads}（経過 {sw.Elapsed.TotalSeconds:0} 秒）---");
            Line($"  meter status = {SmokeFormat.Status(await meter.GetStatusAsync(token), bluetooth: false)}");
            foreach (var (name, read) in vars)
            {
                try { Line($"  {name,-18} = {SmokeFormat.Value(await read())}"); }
                catch (Exception ex) { Line($"  {name,-18} : 読み取り失敗 {Describe(ex)}"); }
            }
            Line($"  DeviceStatuses     = {SmokeFormat.Value(await statuses.GetValueAsync(token))}");
        }
        var rest = TimeSpan.FromSeconds(_o.Seconds) - sw.Elapsed;
        if (rest > TimeSpan.Zero)
        {
            Line($"Event を {rest.TotalSeconds:0} 秒待ちます…");
            await Delay(rest, token);
        }

        await meter.DisconnectAsync(token);
        Line("ThermoHygrometerController.DisconnectAsync（受信停止）");
        if (_measurements == 0)
        {
            Line("注意: MeasurementReceived が 1 回も届きませんでした（MAC・距離・電池・Bluetooth の状態を確認。Windows では 1 分以上待つ）。");
            return 1;
        }
        return 0;
    }

    private static async Task Delay(TimeSpan t, CancellationToken token)
    {
        if (t > TimeSpan.Zero) await Task.Delay(t, token);
    }

    internal static string Describe(Exception ex)
    {
        var code = ex.GetType().GetProperty("ResultCode")?.GetValue(ex);
        var text = code is null ? ex.Message : $"ResultCode=0x{Convert.ToInt32(code):X8} {ex.Message}";
        return $"{ex.GetType().Name}: {text}";
    }

    private void Line(string text)
    {
        lock (_writeLock) _w.WriteLine($"[{DateTime.Now:HH:mm:ss}] {text}");
    }
}
