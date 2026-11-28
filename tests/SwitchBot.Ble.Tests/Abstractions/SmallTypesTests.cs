namespace SwitchBot.Ble.Tests.Abstractions;

public class SmallTypesTests
{
    [Fact]
    public void BluetoothUuid_RoundTripsShortUuid()
    {
        var g = BluetoothUuid.FromShort(0xFD3D);
        Assert.Equal(Guid.Parse("0000fd3d-0000-1000-8000-00805f9b34fb"), g);
        Assert.True(BluetoothUuid.TryGetShort(g, out var s));
        Assert.Equal(0xFD3Du, s);
    }

    [Fact]
    public void BluetoothUuid_NonBaseUuid_IsNotShort()
        => Assert.False(BluetoothUuid.TryGetShort(Guid.Parse("cba20d00-224d-11e6-9fb8-0002a5d5c51b"), out _));

    [Fact]
    public void RetryBackoff_NegativeDelay_Rejected()
        => Assert.Throws<ArgumentException>(() => new RetryBackoff(new[] { TimeSpan.FromSeconds(-1) }));

    [Fact]
    public void RetryBackoff_LastDelayRepeats_AndResetRestarts()
    {
        var b = new RetryBackoff();
        var seq = Enumerable.Range(0, 6).Select(_ => b.NextDelay().TotalSeconds).ToArray();
        Assert.Equal(new double[] { 1, 2, 5, 10, 10, 10 }, seq);
        Assert.Equal(6, b.Attempt);
        b.Reset();
        Assert.Equal(TimeSpan.FromSeconds(1), b.NextDelay());
    }

    [Fact]
    public void BleAddress_Format_RejectsOver48Bits()
        => Assert.Throws<ArgumentOutOfRangeException>(() => BleAddress.Format(1UL << 48));
}
