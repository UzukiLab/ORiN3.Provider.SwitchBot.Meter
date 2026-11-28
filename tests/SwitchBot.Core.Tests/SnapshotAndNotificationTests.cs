namespace SwitchBot.Core.Tests;

/// <summary>機能: Snapshot（同一受信時点の組）と DeviceStatuses（review D10/D16）</summary>
public class SnapshotTests
{
    [Fact]
    public void スナップショットは不変_後の受信で書き換わらない()
    {
        var f = new RegistryFixture();
        f.Registry.Register(TestPackets.T1);
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 20.9, 48));
        var before = f.Registry.GetSnapshot(TestPackets.T1);
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 25.0, 30));
        Assert.Equal(20.9, before.TemperatureC);
        Assert.Equal(25.0, f.Registry.GetSnapshot(TestPackets.T1).TemperatureC);
    }

    [Fact]
    public void スナップショット時刻は読み出し時刻()
    {
        var f = new RegistryFixture();
        f.Registry.Register(TestPackets.T1);
        f.Clock.AdvanceSeconds(42);
        Assert.Equal(f.Now, f.Registry.GetSnapshot(TestPackets.T1).SnapshotTimeUtc);
    }

    [Fact]
    public void 全台のスナップショットはMAC順で登録済みのみ()
    {
        var f = new RegistryFixture();
        f.Registry.Register(TestPackets.W1);
        f.Registry.Register(TestPackets.T1);
        f.Registry.Process(TestPackets.Adv(TestPackets.X1, 20, 50));
        var all = f.Registry.GetAllSnapshots();
        Assert.Equal(new[] { TestPackets.T1, TestPackets.W1 }, all.Select(s => s.Mac).ToArray());
    }

    [Fact]
    public void 並行して更新と読み出しをしても値の組は同じ受信のもの()
    {
        var f = new RegistryFixture();
        f.Registry.Register(TestPackets.T1);
        using var cts = new CancellationTokenSource();
        var writer = Task.Run(() =>
        {
            int i = 0;
            while (!cts.IsCancellationRequested)
            {
                // Encodes the pair so that humidity = (tenths % 99) + 1 is a function of temperature.
                int tenths = i % 400;
                f.Registry.Process(TestPackets.Adv(TestPackets.T1, tenths / 10.0, tenths % 99 + 1, rssi: (short)-(tenths % 100)));
                i++;
            }
        });
        int checkedCount = 0;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 300 || checkedCount < 1000)
        {
            var s = f.Registry.GetSnapshot(TestPackets.T1);
            if (s.TemperatureC is not double t) continue;
            int tenths = (int)Math.Round(t * 10);
            Assert.Equal(tenths % 99 + 1, (int)s.Humidity!.Value);
            Assert.Equal(-(tenths % 100), s.Rssi);
            Assert.Equal(Psychrometrics.Compute(t, s.Humidity.Value)!.Value.DewPointC, s.DewPointC);
            checkedCount++;
        }
        cts.Cancel();
        writer.Wait();
        Assert.True(checkedCount >= 1000);
    }
}

/// <summary>機能: イベント通知の呼び出し方（ロック外・例外の隔離）</summary>
public class NotificationTests
{
    [Fact]
    public void イベントはロックの外で呼ばれる_別スレッドからの読み出しで固まらない()
    {
        var f = new RegistryFixture();
        f.Registry.Register(TestPackets.T1);
        bool readInHandler = false;
        f.Registry.Received += (_, e) =>
        {
            var t = Task.Run(() => f.Registry.GetSnapshot(e.Mac));
            readInHandler = t.Wait(TimeSpan.FromSeconds(5)) && t.Result.IsAlive;
        };
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 20.9, 48));
        Assert.True(readInHandler);
    }

    [Fact]
    public void ハンドラーの例外で受信処理は止まらず報告される()
    {
        var errors = new List<Exception>();
        var clock = new ManualTimeProvider();
        var reg = new MeterRegistry(new MeterRegistryOptions { HandlerError = errors.Add }, clock);
        reg.Register(TestPackets.T1);
        int calls = 0;
        reg.Received += (_, _) => throw new InvalidOperationException("boom");
        reg.Received += (_, _) => calls++;
        reg.Process(TestPackets.Adv(TestPackets.T1, 20.9, 48));
        reg.Process(TestPackets.Adv(TestPackets.T1, 21.9, 48));
        Assert.Equal(2, calls);
        Assert.Equal(2, errors.Count);
        Assert.Equal(21.9, reg.GetSnapshot(TestPackets.T1).TemperatureC);
    }

    [Fact]
    public void 状態変化イベントの順序はAliveChanged_ActiveScan要求_Received()
    {
        var f = new RegistryFixture();
        var order = new List<string>();
        f.Registry.AliveChanged += (_, _) => order.Add("alive");
        f.Registry.ActiveScanRequested += (_, _) => order.Add("scan");
        f.Registry.Received += (_, _) => order.Add("received");
        f.Registry.Register(TestPackets.T1);
        f.Registry.Process(TestPackets.Adv(TestPackets.T1, 20.9, 48));
        Assert.Equal(new[] { "alive", "scan", "received" }, order.ToArray());
    }
}
