using SwitchBot.Ble;

namespace SwitchBot.Core.Tests;

/// <summary>機能: Windows の定期アクティブスキャンと復帰時の短時間アクティブ（設計書 3.1/4.1、review D12）</summary>
public class ActiveScanSchedulerTests
{
    private static (ActiveScanScheduler S, ManualTimeProvider C) Make(int interval = 3600, int duration = 30, int minGap = 60, bool onStart = true)
    {
        var c = new ManualTimeProvider();
        var s = new ActiveScanScheduler(new ActiveScanSchedulerOptions
        {
            IntervalSec = interval, DurationSec = duration, MinGapSec = minGap, BurstOnStart = onStart,
        }, c);
        return (s, c);
    }

    [Fact]
    public void 開始直後に1回アクティブ_期間後にパッシブ()
    {
        var (s, c) = Make();
        Assert.Equal(BleScanMode.Active, s.Evaluate());
        c.AdvanceSeconds(29);
        Assert.Equal(BleScanMode.Active, s.Evaluate());
        c.AdvanceSeconds(1);
        Assert.Equal(BleScanMode.Passive, s.Evaluate());
    }

    [Fact]
    public void 開始時バーストなしの設定()
    {
        var (s, _) = Make(onStart: false);
        Assert.Equal(BleScanMode.Passive, s.Evaluate());
    }

    [Fact]
    public void 間隔ごとに定期バースト()
    {
        var (s, c) = Make(interval: 3600, duration: 30, onStart: false);
        s.Evaluate();
        c.AdvanceSeconds(3599);
        Assert.Equal(BleScanMode.Passive, s.Evaluate());
        c.AdvanceSeconds(1);
        Assert.Equal(BleScanMode.Active, s.Evaluate());
        c.AdvanceSeconds(30);
        Assert.Equal(BleScanMode.Passive, s.Evaluate());
        c.AdvanceSeconds(3570);
        Assert.Equal(BleScanMode.Active, s.Evaluate());
    }

    [Fact]
    public void 間隔0では定期バーストなし_要求には応じる()
    {
        var (s, c) = Make(interval: 0, onStart: false);
        c.AdvanceSeconds(100000);
        Assert.Equal(BleScanMode.Passive, s.Evaluate());
        s.Request();
        Assert.Equal(BleScanMode.Active, s.Evaluate());
    }

    [Fact]
    public void バースト中の要求はまとめて延長しない()
    {
        var (s, c) = Make();
        s.Evaluate();
        c.AdvanceSeconds(10);
        s.Request();
        s.Request();
        c.AdvanceSeconds(20);
        Assert.Equal(BleScanMode.Passive, s.Evaluate());
        c.AdvanceSeconds(1000);
        Assert.Equal(BleScanMode.Passive, s.Evaluate());
    }

    [Fact]
    public void バースト終了直後の要求は最小間隔を空けて1回だけ実行()
    {
        var (s, c) = Make(minGap: 60);
        s.Evaluate();
        c.AdvanceSeconds(30);
        Assert.Equal(BleScanMode.Passive, s.Evaluate());
        s.Request();
        s.Request();
        c.AdvanceSeconds(59);
        Assert.Equal(BleScanMode.Passive, s.Evaluate());
        c.AdvanceSeconds(1);
        Assert.Equal(BleScanMode.Active, s.Evaluate());
        c.AdvanceSeconds(30);
        Assert.Equal(BleScanMode.Passive, s.Evaluate());
        c.AdvanceSeconds(120);
        Assert.Equal(BleScanMode.Passive, s.Evaluate());
    }

    [Fact]
    public void 要求によるバーストで定期バーストの時計もリセットされる()
    {
        var (s, c) = Make(interval: 3600, duration: 30, onStart: false);
        s.Evaluate();
        c.AdvanceSeconds(3000);
        s.Request();
        Assert.Equal(BleScanMode.Active, s.Evaluate());  // 3000..3030
        c.AdvanceSeconds(600);                            // 3600: original periodic time
        Assert.Equal(BleScanMode.Passive, s.Evaluate());
        c.AdvanceSeconds(3000);                           // 6600 = 3000 + 3600
        Assert.Equal(BleScanMode.Active, s.Evaluate());
    }

    [Fact]
    public void 定期バーストも最小間隔を守る()
    {
        var (s, c) = Make(interval: 50, duration: 10, minGap: 60, onStart: false);
        s.Evaluate();
        c.AdvanceSeconds(45);
        s.Request();
        Assert.Equal(BleScanMode.Active, s.Evaluate());  // 45..55, next periodic 95
        c.AdvanceSeconds(50);                             // 95: due, but only 40 s since the burst ended
        Assert.Equal(BleScanMode.Passive, s.Evaluate());
        c.AdvanceSeconds(20);                             // 115: gap 60 reached
        Assert.Equal(BleScanMode.Active, s.Evaluate());
    }

    [Theory]
    [InlineData(3600, 0)]
    [InlineData(3600, -1)]
    [InlineData(30, 30)]
    [InlineData(30, 60)]
    public void 不正な設定は拒否(int interval, int duration)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ActiveScanScheduler(new ActiveScanSchedulerOptions { IntervalSec = interval, DurationSec = duration }));
    }

    [Fact]
    public void 最小間隔の負値は拒否()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ActiveScanScheduler(new ActiveScanSchedulerOptions { MinGapSec = -1 }));
    }
}
