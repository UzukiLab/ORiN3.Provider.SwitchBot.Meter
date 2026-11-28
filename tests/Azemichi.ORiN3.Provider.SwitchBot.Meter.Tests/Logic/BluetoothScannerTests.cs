using System.Text.Json;
using SwitchBot.Ble;
using SwitchBot.Ble.Loader;
using SwitchBot.Core;
using SwitchBot.Meter.ProviderLogic;

namespace Azemichi.ORiN3.Provider.SwitchBot.Meter.Tests.Logic;

internal sealed class ScannerFixture : IAsyncDisposable
{
    public ManualTimeProvider Clock { get; } = new();
    public FakeSourceProvider Sources { get; } = new();
    public BluetoothScanner Scanner { get; }
    public List<IDictionary<string, object?>> Unknown { get; } = new();

    public ScannerFixture(string optionJson = "{}")
    {
        Scanner = new BluetoothScanner(BluetoothControllerOptions.Parse(J.Parse(optionJson)), Sources,
            new BluetoothScannerSettings { TimeProvider = Clock, TickInterval = Timeout.InfiniteTimeSpan });
        Scanner.UnknownDeviceDetected += (_, n) => Unknown.Add(n);
    }

    public MeterChannel Add(string json = """{"MAC Address":"C1:23:45:67:89:AB"}""")
        => Scanner.AddMeter(ThermoHygrometerControllerOptions.Parse(J.Parse(json)));

    public ValueTask DisposeAsync() => Scanner.DisposeAsync();
}

/// <summary>機能: BluetoothController の実体（Connect = スキャン開始、Disconnect = 停止、エラーコード 10章）</summary>
public class BluetoothScannerTests
{
    [Fact]
    public async Task Connect_でバックエンドを作ってスキャン開始()
    {
        await using var f = new ScannerFixture("""{"Adapter Name":"hci1"}""");
        Assert.False(f.Scanner.IsScanning);
        await f.Scanner.ConnectAsync();
        Assert.True(f.Scanner.IsScanning);
        var src = Assert.Single(f.Sources.Created);
        Assert.Equal("hci1", src.Options.AdapterName);
        Assert.True(src.IsRunning);
        Assert.Equal(0x3, f.Scanner.ComputeStatus(0x1 | 0x2));
    }

    [Fact]
    public async Task アダプター名が空なら既定のアダプター_null_を渡す()
    {
        await using var f = new ScannerFixture();
        await f.Scanner.ConnectAsync();
        Assert.Null(f.Sources.Last.Options.AdapterName);
    }

    [Fact]
    public async Task 二重_Connect_は共通コード_CommunicationAlreadyConnected()
    {
        await using var f = new ScannerFixture();
        await f.Scanner.ConnectAsync();
        var ex = await Assert.ThrowsAsync<MeterProviderException>(() => f.Scanner.ConnectAsync());
        Assert.Equal(ProviderResultCodes.CommunicationAlreadyConnected, ex.ResultCode);
        Assert.Single(f.Sources.Created);
    }

    [Fact]
    public async Task Disconnect_で停止と破棄_もう一度_Connect_できる()
    {
        await using var f = new ScannerFixture();
        await f.Scanner.ConnectAsync();
        var first = f.Sources.Last;
        await f.Scanner.DisconnectAsync();
        Assert.False(f.Scanner.IsScanning);
        Assert.True(first.Disposed);
        Assert.Equal(1, first.StopCount);
        Assert.Equal(0x1, f.Scanner.ComputeStatus(0x1));
        await f.Scanner.ConnectAsync();
        Assert.Equal(2, f.Sources.Created.Count);
    }

    [Fact]
    public async Task 未接続の_Disconnect_は何もしない()
    {
        await using var f = new ScannerFixture();
        await f.Scanner.DisconnectAsync();
        Assert.Empty(f.Sources.Created);
    }

    [Fact]
    public async Task 対応外OS_は_0x10100201()
    {
        await using var f = new ScannerFixture();
        f.Sources.CreateException = new PlatformNotSupportedException("macOS is not supported");
        var ex = await Assert.ThrowsAsync<MeterProviderException>(() => f.Scanner.ConnectAsync());
        Assert.Equal(0x10100201, ex.ResultCode);
        Assert.Contains("macOS is not supported", ex.Message);
        Assert.False(f.Scanner.IsScanning);
    }

    [Fact]
    public async Task バックエンド_DLL_が読めなければ_0x10100201()
    {
        await using var f = new ScannerFixture();
        f.Sources.CreateException = new BleBackendLoadException(BleBackendKind.Windows, "x.dll", "not found");
        var ex = await Assert.ThrowsAsync<MeterProviderException>(() => f.Scanner.ConnectAsync());
        Assert.Equal(ProviderResultCodes.ScanStartFailed, ex.ResultCode);
        Assert.Contains("not found", ex.Message);
    }

    [Fact]
    public async Task スキャン開始で例外なら_0x10100201_で後片付け()
    {
        await using var f = new ScannerFixture();
        f.Sources.Factory = o => new FakeSource(o) { StartException = new InvalidOperationException("WinRT error 0x8007") };
        var ex = await Assert.ThrowsAsync<MeterProviderException>(() => f.Scanner.ConnectAsync());
        Assert.Equal(ProviderResultCodes.ScanStartFailed, ex.ResultCode);
        Assert.Contains("WinRT error 0x8007", ex.Message);
        Assert.True(f.Sources.Last.Disposed);
        Assert.False(f.Scanner.IsScanning);
    }

    [Fact]
    public async Task 開始時にアダプターが使えなければ_0x10100200_理由をメッセージに入れて停止()
    {
        await using var f = new ScannerFixture();
        f.Sources.Factory = o => new FakeSource(o) { StateOnStart = BleAdapterState.Unavailable, ReasonOnStart = "No Bluetooth adapter (hci0)" };
        var ex = await Assert.ThrowsAsync<MeterProviderException>(() => f.Scanner.ConnectAsync());
        Assert.Equal(0x10100200, ex.ResultCode);
        Assert.Contains("No Bluetooth adapter (hci0)", ex.Message);
        Assert.False(f.Scanner.IsScanning);
        Assert.True(f.Sources.Last.Disposed);
        Assert.False(f.Sources.Last.IsRunning);
    }

    [Fact]
    public async Task 接続後にアダプターが落ちたら_bit16_で知らせ_bit1_は落とす_復帰で戻る()
    {
        await using var f = new ScannerFixture();
        await f.Scanner.ConnectAsync();
        f.Sources.Last.SetAdapterState(BleAdapterState.Unavailable, "Powered=false");
        Assert.Equal(0x10001, f.Scanner.ComputeStatus(0x1 | 0x2));
        Assert.Equal("Powered=false", f.Scanner.LastAdapterReason);
        f.Sources.Last.SetAdapterState(BleAdapterState.Available, "scanning");
        Assert.Equal(0x3, f.Scanner.ComputeStatus(0x1 | 0x2));
    }

    [Fact]
    public async Task アクティブスキャンの間隔と長さが効く_Windows_型パッシブ対応バックエンド()
    {
        await using var f = new ScannerFixture("""{"Active Scan Interval Seconds":600,"Active Scan Duration Seconds":10}""");
        await f.Scanner.ConnectAsync();
        var src = f.Sources.Last;
        Assert.Equal(BleScanMode.Active, src.CurrentMode); // start-up burst
        f.Clock.AdvanceSeconds(10);
        await f.Scanner.TickAsync();
        Assert.Equal(BleScanMode.Passive, src.CurrentMode);
        f.Clock.AdvanceSeconds(590);
        await f.Scanner.TickAsync();
        Assert.Equal(BleScanMode.Active, src.CurrentMode);
    }

    [Fact]
    public async Task パッシブ非対応バックエンド_Linux_は常時アクティブ()
    {
        await using var f = new ScannerFixture();
        f.Sources.Factory = o => new FakeSource(o) { SupportsPassive = false };
        await f.Scanner.ConnectAsync();
        f.Clock.AdvanceSeconds(100);
        await f.Scanner.TickAsync();
        Assert.Equal(BleScanMode.Active, f.Sources.Last.CurrentMode);
        Assert.Empty(f.Sources.Last.ModeChanges);
    }

    [Fact]
    public async Task 同じ_MAC_の温湿度計は2つ作れない_0x10100301_表記ゆれも同じ_MAC()
    {
        await using var f = new ScannerFixture();
        f.Add();
        var ex = Assert.Throws<MeterProviderException>(() => f.Add("""{"MAC Address":"c123456789ab"}"""));
        Assert.Equal(0x10100301, ex.ResultCode);
        Assert.Contains("C1:23:45:67:89:AB", ex.Message);
    }

    [Fact]
    public async Task 削除すれば同じ_MAC_をまた作れる()
    {
        await using var f = new ScannerFixture();
        var ch = f.Add();
        f.Scanner.RemoveMeter(ch);
        f.Add();
    }

    [Fact]
    public async Task 未登録の温湿度計は_DiscoveredDevices_に載り_初回だけ_UnknownDeviceDetected()
    {
        await using var f = new ScannerFixture();
        await f.Scanner.ConnectAsync();
        f.Sources.Last.Emit(Adv.Measurement(Adv.W1, 12.6, 75, rssi: -72, length: 12));
        f.Sources.Last.Emit(Adv.Measurement(Adv.W1, 12.7, 75, rssi: -71, length: 12));
        var list = f.Scanner.GetDiscoveredDevices();
        var e = (IDictionary<string, object?>)Assert.Single(list);
        Assert.Equal("E4:56:78:9A:BC:DE", e["MacAddress"]);
        Assert.Equal(-71, e["Rssi"]);
        Assert.Null(e["Model"]);
        var n = Assert.Single(f.Unknown);
        Assert.Equal("E4:56:78:9A:BC:DE", n["MacAddress"]);
        Assert.Equal(-72, n["Rssi"]);
        Assert.Equal(f.Clock.GetUtcNow().UtcDateTime, n["Time"]);
    }

    [Fact]
    public async Task UnknownDeviceDetected_は一覧から消えて戻っても再通知しない()
    {
        await using var f = new ScannerFixture();
        await f.Scanner.ConnectAsync();
        f.Sources.Last.Emit(Adv.Measurement(Adv.W1, 12.6, 75, length: 12));
        f.Clock.Advance(TimeSpan.FromHours(2)); // discovery retention 1 h
        await f.Scanner.TickAsync();
        Assert.Empty(f.Scanner.GetDiscoveredDevices());
        f.Sources.Last.Emit(Adv.Measurement(Adv.W1, 12.6, 75, length: 12));
        Assert.Single(f.Scanner.GetDiscoveredDevices());
        Assert.Single(f.Unknown);
    }

    [Fact]
    public async Task 登録済みは_DiscoveredDevices_に載らず_登録で一覧から消える()
    {
        await using var f = new ScannerFixture();
        await f.Scanner.ConnectAsync();
        f.Sources.Last.Emit(Adv.Measurement(Adv.T1, 20, 50));
        Assert.Single(f.Scanner.GetDiscoveredDevices());
        f.Add();
        Assert.Empty(f.Scanner.GetDiscoveredDevices());
        f.Sources.Last.Emit(Adv.Measurement(Adv.T1, 20, 50));
        Assert.Empty(f.Scanner.GetDiscoveredDevices());
    }

    [Fact]
    public async Task DeviceStatuses_は登録済み全台()
    {
        await using var f = new ScannerFixture();
        f.Add();
        f.Add("""{"MAC Address":"E4:56:78:9A:BC:DE"}""");
        await f.Scanner.ConnectAsync();
        f.Sources.Last.Emit(Adv.Measurement(Adv.T1, 20, 50, rssi: -55));
        var a = f.Scanner.GetDeviceStatuses();
        Assert.Equal(2, a.Length);
        var t = (IDictionary<string, object?>)a[0];
        var w = (IDictionary<string, object?>)a[1];
        Assert.Equal("C1:23:45:67:89:AB", t["MacAddress"]);
        Assert.Equal(true, t["IsAlive"]);
        Assert.Equal(-55, t["Rssi"]);
        Assert.Equal("E4:56:78:9A:BC:DE", w["MacAddress"]);
        Assert.Equal(false, w["IsAlive"]);
        Assert.Null(w["LastReceived"]);
    }

    [Fact]
    public async Task Dispose_で停止()
    {
        var f = new ScannerFixture();
        await f.Scanner.ConnectAsync();
        await f.DisposeAsync();
        Assert.True(f.Sources.Last.Disposed);
        Assert.False(f.Scanner.IsScanning);
    }

    [Fact]
    public async Task UnknownDeviceDetected_のハンドラ例外はスキャンに影響しない()
    {
        var errors = new List<Exception>();
        var sources = new FakeSourceProvider();
        await using var s = new BluetoothScanner(BluetoothControllerOptions.Parse(J.Parse("{}")), sources,
            new BluetoothScannerSettings { TickInterval = Timeout.InfiniteTimeSpan, HandlerError = errors.Add });
        s.UnknownDeviceDetected += (_, _) => throw new InvalidOperationException("boom");
        await s.ConnectAsync();
        sources.Last.Emit(Adv.Measurement(Adv.W1, 12.6, 75, length: 12));
        Assert.Single(s.GetDiscoveredDevices());
        Assert.Contains(errors, e => e.Message == "boom");
    }
}

/// <summary>機能: ThermoHygrometerController の実体（Connect = 受信開始、途絶中は null、未接続の読み取りは共通コード）</summary>
public class MeterChannelTests
{
    [Fact]
    public async Task 未接続の読み取りは_CommunicationNotConnected()
    {
        await using var f = new ScannerFixture();
        var ch = f.Add();
        var ex = Assert.Throws<MeterProviderException>(() => ch.GetValue(MeterValueKind.Temperature));
        Assert.Equal(ProviderResultCodes.CommunicationNotConnected, ex.ResultCode);
    }

    [Fact]
    public async Task 二重_Connect_は_CommunicationAlreadyConnected_Disconnect_後は再接続できる()
    {
        await using var f = new ScannerFixture();
        var ch = f.Add();
        ch.Connect();
        Assert.Equal(ProviderResultCodes.CommunicationAlreadyConnected, Assert.Throws<MeterProviderException>(() => ch.Connect()).ResultCode);
        ch.Disconnect();
        ch.Disconnect(); // idempotent
        ch.Connect();
    }

    [Fact]
    public async Task 親がスキャン停止中でも_Connect_でき_値は_null_スキャン開始後に入る()
    {
        await using var f = new ScannerFixture();
        var ch = f.Add();
        ch.Connect();
        Assert.Null(ch.GetValue(MeterValueKind.Temperature));
        Assert.Equal(false, ch.GetValue(MeterValueKind.IsAlive));
        await f.Scanner.ConnectAsync();
        f.Sources.Last.Emit(Adv.Measurement(Adv.T1, 13.1, 67, rssi: -61));
        Assert.Equal(13.1, (double?)ch.GetValue(MeterValueKind.Temperature));
        Assert.Equal(67.0, (double?)ch.GetValue(MeterValueKind.Humidity));
        Assert.Equal(-61, (int?)ch.GetValue(MeterValueKind.Rssi));
        Assert.Equal(true, ch.GetValue(MeterValueKind.IsAlive));
        Assert.Equal(f.Clock.GetUtcNow().UtcDateTime, (DateTime?)ch.GetValue(MeterValueKind.LastReceived));
    }

    [Fact]
    public async Task 単位は_Controller_の_option()
    {
        await using var f = new ScannerFixture();
        var ch = f.Add("""{"MAC Address":"C1:23:45:67:89:AB","Temperature Unit":"Fahrenheit","Saturation Deficit Unit":"kPa"}""");
        ch.Connect();
        await f.Scanner.ConnectAsync();
        f.Sources.Last.Emit(Adv.Measurement(Adv.T1, 13.1, 67));
        Assert.Equal(55.58, (double)ch.GetValue(MeterValueKind.Temperature)!, 9);
        Assert.Equal(0.50, (double)ch.GetValue(MeterValueKind.SaturationDeficit)!, 2);
    }

    [Fact]
    public async Task 電池と機種はスキャン応答で入り_途絶で_null_になり受信再開でも_null_のまま()
    {
        await using var f = new ScannerFixture("""{"Active Scan Interval Seconds":0}""");
        var ch = f.Add("""{"MAC Address":"C1:23:45:67:89:AB","Stale Timeout Seconds":60}""");
        ch.Connect();
        await f.Scanner.ConnectAsync();
        var src = f.Sources.Last;
        src.Emit(Adv.Measurement(Adv.T1, 20, 50));
        src.Emit(Adv.ScanResponse(Adv.T1, 'T', 96));
        Assert.Equal(96, (int?)ch.GetValue(MeterValueKind.Battery));
        Assert.Equal("Meter", ch.GetValue(MeterValueKind.Model));
        f.Clock.AdvanceSeconds(61);
        Assert.Null(ch.GetValue(MeterValueKind.Battery));
        Assert.Null(ch.GetValue(MeterValueKind.Temperature));
        src.Emit(Adv.Measurement(Adv.T1, 20, 50));
        Assert.Equal(20.0, (double?)ch.GetValue(MeterValueKind.Temperature));
        Assert.Null(ch.GetValue(MeterValueKind.Battery));
        Assert.Null(ch.GetValue(MeterValueKind.Model));
    }

    [Fact]
    public async Task MeasurementReceived_は受信中だけ_受信ごとに通知()
    {
        await using var f = new ScannerFixture();
        var ch = f.Add();
        var got = new List<IDictionary<string, object?>>();
        ch.MeasurementReceived += (_, n) => got.Add(n);
        await f.Scanner.ConnectAsync();
        f.Sources.Last.Emit(Adv.Measurement(Adv.T1, 20, 50));
        Assert.Empty(got);
        ch.Connect();
        f.Sources.Last.Emit(Adv.Measurement(Adv.T1, 20.5, 51, rssi: -58));
        f.Sources.Last.Emit(Adv.Measurement(Adv.T1, 20.6, 51));
        Assert.Equal(2, got.Count);
        Assert.Equal(20.5, got[0]["Temperature"]);
        Assert.Equal(-58, got[0]["Rssi"]);
        ch.Disconnect();
        f.Sources.Last.Emit(Adv.Measurement(Adv.T1, 20.7, 51));
        Assert.Equal(2, got.Count);
    }

    [Fact]
    public async Task スキャン応答だけでは_MeasurementReceived_を出さない()
    {
        await using var f = new ScannerFixture();
        var ch = f.Add();
        var got = new List<IDictionary<string, object?>>();
        ch.MeasurementReceived += (_, n) => got.Add(n);
        ch.Connect();
        await f.Scanner.ConnectAsync();
        f.Sources.Last.Emit(Adv.ScanResponse(Adv.T1, 'T', 90));
        Assert.Empty(got);
    }

    [Fact]
    public async Task AliveChanged_初回受信で_true_途絶で_false_親の停止でも_false()
    {
        await using var f = new ScannerFixture();
        var ch = f.Add("""{"MAC Address":"C1:23:45:67:89:AB","Stale Timeout Seconds":30}""");
        var got = new List<IDictionary<string, object?>>();
        ch.AliveChanged += (_, n) => got.Add(n);
        ch.Connect();
        await f.Scanner.ConnectAsync();
        var t0 = f.Clock.GetUtcNow().UtcDateTime;
        f.Sources.Last.Emit(Adv.Measurement(Adv.T1, 20, 50));
        Assert.Equal(true, Assert.Single(got)["IsAlive"]);
        f.Clock.AdvanceSeconds(30);
        await f.Scanner.TickAsync();
        Assert.Equal(2, got.Count);
        Assert.Equal(false, got[1]["IsAlive"]);
        Assert.Equal(t0, got[1]["LastReceived"]);
        Assert.Equal(t0.AddSeconds(30), got[1]["Time"]);
        f.Sources.Last.Emit(Adv.Measurement(Adv.T1, 20, 50));
        await f.Scanner.DisconnectAsync();
        Assert.Equal(4, got.Count);
        Assert.Equal(false, got[3]["IsAlive"]);
    }

    [Fact]
    public async Task AliveChanged_は受信中でなければ通知しない()
    {
        await using var f = new ScannerFixture();
        var ch = f.Add();
        var got = new List<IDictionary<string, object?>>();
        ch.AliveChanged += (_, n) => got.Add(n);
        await f.Scanner.ConnectAsync();
        f.Sources.Last.Emit(Adv.Measurement(Adv.T1, 20, 50));
        Assert.Empty(got);
    }

    [Fact]
    public async Task 状態ビット_bit1_受信中_bit16_生存中_生存は_Connect_と独立()
    {
        await using var f = new ScannerFixture();
        var ch = f.Add();
        Assert.Equal(0x1, ch.ComputeStatus(0x1 | 0x2));
        await f.Scanner.ConnectAsync();
        f.Sources.Last.Emit(Adv.Measurement(Adv.T1, 20, 50));
        Assert.Equal(0x10001, ch.ComputeStatus(0x1));
        ch.Connect();
        Assert.Equal(0x10003, ch.ComputeStatus(0x1 | 0x2));
        Assert.True(ch.IsReceiving);
    }

    [Fact]
    public async Task Snapshot_の値()
    {
        await using var f = new ScannerFixture();
        var ch = f.Add();
        ch.Connect();
        await f.Scanner.ConnectAsync();
        f.Sources.Last.Emit(Adv.Measurement(Adv.T1, 13.1, 67));
        var d = Assert.IsType<Dictionary<string, object?>>(ch.GetValue(MeterValueKind.Snapshot));
        Assert.Equal(13.1, d["Temperature"]);
        Assert.Equal(true, d["IsAlive"]);
    }

    [Fact]
    public async Task 削除後の_MeterChannel_は通知しない()
    {
        await using var f = new ScannerFixture();
        var ch = f.Add();
        var got = new List<IDictionary<string, object?>>();
        ch.MeasurementReceived += (_, n) => got.Add(n);
        ch.Connect();
        await f.Scanner.ConnectAsync();
        f.Scanner.RemoveMeter(ch);
        f.Sources.Last.Emit(Adv.Measurement(Adv.T1, 20, 50));
        Assert.Empty(got);
    }

    [Fact]
    public async Task 通知ハンドラの例外は受信処理に影響しない()
    {
        var errors = new List<Exception>();
        var sources = new FakeSourceProvider();
        await using var s = new BluetoothScanner(BluetoothControllerOptions.Parse(J.Parse("{}")), sources,
            new BluetoothScannerSettings { TickInterval = Timeout.InfiniteTimeSpan, HandlerError = errors.Add });
        var ch = s.AddMeter(ThermoHygrometerControllerOptions.Parse(J.Parse("""{"MAC Address":"C1:23:45:67:89:AB"}""")));
        ch.MeasurementReceived += (_, _) => throw new InvalidOperationException("bad handler");
        ch.Connect();
        await s.ConnectAsync();
        sources.Last.Emit(Adv.Measurement(Adv.T1, 20, 50));
        Assert.Equal(20.0, (double?)ch.GetValue(MeterValueKind.Temperature));
        Assert.Contains(errors, e => e.Message == "bad handler");
    }
}

/// <summary>機能: 1 アダプターにつき BluetoothController は 1 つ（0x10100202）</summary>
public class AdapterClaimsTests
{
    [Fact]
    public void 同じアダプター名は2つ目で_0x10100202()
    {
        var c = new AdapterClaims(isWindows: false);
        using var a = c.Claim("hci0");
        var ex = Assert.Throws<MeterProviderException>(() => c.Claim("hci0"));
        Assert.Equal(0x10100202, ex.ResultCode);
        using var b = c.Claim("hci1");
    }

    [Fact]
    public void 解放すれば再び使える()
    {
        var c = new AdapterClaims(isWindows: false);
        c.Claim("").Dispose();
        using var again = c.Claim("");
    }

    [Fact]
    public void Windows_ではアダプター名を無視するので2つ目は名前が違ってもエラー()
    {
        var c = new AdapterClaims(isWindows: true);
        using var a = c.Claim("");
        Assert.Equal(ProviderResultCodes.AdapterAlreadyInUse, Assert.Throws<MeterProviderException>(() => c.Claim("hci1")).ResultCode);
    }

    [Fact]
    public void 二重解放しても他の確保は消えない()
    {
        var c = new AdapterClaims(isWindows: false);
        var a = c.Claim("hci0");
        a.Dispose();
        using var b = c.Claim("hci0");
        a.Dispose();
        Assert.Throws<MeterProviderException>(() => c.Claim("hci0"));
    }
}

/// <summary>機能: 固有・共通 ResultCode の値（設計書 10章、Design.ORiN3.Common の値は Provider テストで照合）</summary>
public class ProviderResultCodesTests
{
    [Fact]
    public void 固有コード()
    {
        Assert.Equal(0x10100200, ProviderResultCodes.AdapterUnavailable);
        Assert.Equal(0x10100201, ProviderResultCodes.ScanStartFailed);
        Assert.Equal(0x10100202, ProviderResultCodes.AdapterAlreadyInUse);
        Assert.Equal(0x10100300, ProviderResultCodes.InvalidMacAddress);
        Assert.Equal(0x10100301, ProviderResultCodes.MeterAlreadyExists);
    }

    [Fact]
    public void 例外はコードとメッセージを持つ()
    {
        var ex = new MeterProviderException(ProviderResultCodes.ScanStartFailed, "x");
        Assert.Equal("x", ex.Message);
        Assert.Equal(0x10100201, ex.ResultCode);
        Assert.Same(ex, new MeterProviderException(1, "y", ex).InnerException);
    }

    [Fact]
    public void 既定のバックエンド提供元は_Loader()
        => Assert.IsType<LoaderBleSourceProvider>(BluetoothScanner.DefaultSourceProvider);
}
