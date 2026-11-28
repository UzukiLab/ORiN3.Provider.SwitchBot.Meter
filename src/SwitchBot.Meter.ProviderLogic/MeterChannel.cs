using SwitchBot.Core;

namespace SwitchBot.Meter.ProviderLogic;

/// <summary>
/// Runtime of one ThermoHygrometerController (設計書 3.2) without ORiN3. Connect = start receiving (value reads and
/// notifications), Disconnect = stop. The meter stays registered in the scanner while the controller exists, so it is
/// never reported as an unknown device. Reading a value while not connected → CommunicationNotConnected (common code,
/// same as PATLITE WDR); connected but nothing received / stale → null (設計書 4.1).
/// </summary>
public sealed class MeterChannel
{
    private readonly object _gate = new();
    private readonly BluetoothScanner _scanner;
    private bool _receiving;
    private bool _detached;

    internal MeterChannel(BluetoothScanner scanner, ThermoHygrometerControllerOptions options)
    {
        _scanner = scanner;
        Options = options;
    }

    public ThermoHygrometerControllerOptions Options { get; }

    public MacAddress MacAddress => Options.MacAddress;

    public bool IsReceiving
    {
        get { lock (_gate) return _receiving; }
    }

    /// <summary>MeasurementReceivedEvent payload, raised for every temperature/humidity reception while receiving.</summary>
    public event EventHandler<IDictionary<string, object?>>? MeasurementReceived;

    /// <summary>AliveChangedEvent payload, raised on every IsAlive transition while receiving.</summary>
    public event EventHandler<IDictionary<string, object?>>? AliveChanged;

    public void Connect()
    {
        lock (_gate)
        {
            if (_receiving)
                throw new MeterProviderException(ProviderResultCodes.CommunicationAlreadyConnected,
                    $"The ThermoHygrometerController ({MacAddress}) is already connected. Call DisconnectAsync first.");
            _receiving = true;
        }
    }

    /// <summary>No-op when not connected.</summary>
    public void Disconnect()
    {
        lock (_gate) _receiving = false;
    }

    /// <summary>bit1 = receiving (connected), bit16 = alive (received within Stale Timeout Seconds; independent of Connect, like WDR's "joined" bit).</summary>
    public int ComputeStatus(int current)
    {
        bool alive = _scanner.TryGetSnapshot(MacAddress, out var s) && s!.IsAlive;
        return StatusFlags.ForThermoHygrometerController(current, IsReceiving, alive);
    }

    public object? GetValue(MeterValueKind kind)
    {
        if (!IsReceiving)
            throw new MeterProviderException(ProviderResultCodes.CommunicationNotConnected,
                $"The ThermoHygrometerController ({MacAddress}) is not connected. Call ConnectAsync before reading values.");
        return MeterValues.Get(_scanner.GetSnapshot(MacAddress), kind, Options.Units);
    }

    internal void Detach()
    {
        lock (_gate)
        {
            _detached = true;
            _receiving = false;
        }
    }

    internal void OnReceived(MeterReceivedEventArgs e)
    {
        if (!ShouldNotify()) return;
        Raise(MeasurementReceived, Notifications.MeasurementReceived(e, Options.Units));
    }

    internal void OnAliveChanged(MeterAliveChangedEventArgs e)
    {
        if (!ShouldNotify()) return;
        Raise(AliveChanged, Notifications.AliveChanged(e));
    }

    private bool ShouldNotify()
    {
        lock (_gate) return _receiving && !_detached;
    }

    private void Raise(EventHandler<IDictionary<string, object?>>? handler, IDictionary<string, object?> payload)
    {
        if (handler is null) return;
        foreach (EventHandler<IDictionary<string, object?>> h in handler.GetInvocationList())
        {
            try { h(this, payload); }
            catch (Exception ex) { _scanner.ReportHandlerError(ex); }
        }
    }
}
