namespace SwitchBot.Meter.ProviderLogic;

/// <summary>GetStatusAsync bits (設計書 3.1 / 3.2). bit0 = alive (always on, ORiN3 common manual).</summary>
public static class StatusFlags
{
    public const int Alive = 0x1;
    /// <summary>bit1: Connected/Opened/Started in ORiN3 terms — scanning (BluetoothController) / receiving (ThermoHygrometerController).</summary>
    public const int Running = 0x2;
    /// <summary>bit16 (provider specific): adapter error (BluetoothController) / alive (ThermoHygrometerController).</summary>
    public const int ProviderBit16 = 0x10000;

    public static int ForBluetoothController(int current, bool scanning, bool adapterError)
        => Apply(current, scanning, adapterError);

    public static int ForThermoHygrometerController(int current, bool receiving, bool alive)
        => Apply(current, receiving, alive);

    private static int Apply(int current, bool bit1, bool bit16)
    {
        int s = current & ~(Running | ProviderBit16);
        if (bit1) s |= Running;
        if (bit16) s |= ProviderBit16;
        return s;
    }
}
