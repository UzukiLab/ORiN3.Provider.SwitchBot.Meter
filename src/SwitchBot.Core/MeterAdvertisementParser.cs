using SwitchBot.Ble;

namespace SwitchBot.Core;

/// <summary>Reason a manufacturer-data payload was rejected (review S4).</summary>
public enum MeterDataError
{
    None = 0,
    TooShort,
    /// <summary>Temperature 0.0 and humidity 0 (仕様書 2.3: treated as invalid).</summary>
    AllZero,
    /// <summary>Humidity 0 %: dew point is undefined (ln 0), treated as invalid.</summary>
    HumidityZero,
    HumidityOutOfRange,
    /// <summary>Decimal nibble (byte8 low 4 bits) greater than 9.</summary>
    TemperatureDecimalOutOfRange,
}

/// <summary>Values carried in the passive advertisement (manufacturer data, company 0x0969).</summary>
/// <param name="EmbeddedMac">Bytes 0-5: device MAC (equals the advertiser address on verified models).</param>
/// <param name="TemperatureC">Degrees Celsius, 0.1 resolution.</param>
/// <param name="Humidity">Relative humidity %RH (1..100).</param>
/// <param name="FahrenheitDisplay">byte10 bit7: the device DISPLAYS °F. Per the vendor docs the transmitted
/// value is still Celsius — UNVERIFIED on hardware (仕様書 9.1). Output unit conversion is independent of this.</param>
/// <param name="PayloadLength">Payload length without the company id (11 for 'T', 12 for 'w').</param>
/// <param name="Raw">Payload bytes as received (bytes 6, 7 and 11 are not understood yet).</param>
public sealed record MeterManufacturerData(
    MacAddress EmbeddedMac,
    double TemperatureC,
    int Humidity,
    bool FahrenheitDisplay,
    int PayloadLength,
    byte[] Raw);

/// <summary>Values carried in the scan response (service data UUID 0xFD3D).</summary>
/// <param name="ModelByte">byte0 &amp; 0x7F.</param>
/// <param name="Bit7Flag">byte0 bit7 (encrypted/reserved; meaning unverified).</param>
/// <param name="BatteryPercent">byte2 &amp; 0x7F, null if absent or &gt; 100.</param>
public sealed record MeterServiceData(byte ModelByte, bool Bit7Flag, int? BatteryPercent)
{
    public string ModelName => MeterModels.GetName(ModelByte);
    public bool IsMeter => MeterModels.IsMeter(ModelByte);
}

/// <summary>Stateless decoder for SwitchBot meter advertisements (仕様書 2.2 / 2.3).</summary>
public static class MeterAdvertisementParser
{
    /// <summary>Woan Technology (SwitchBot) company id.</summary>
    public const ushort CompanyId = 0x0969;

    public static readonly Guid ServiceUuid = BluetoothUuid.FromShort(0xFD3D);

    /// <summary>Older service data UUID, treated the same (documented only, unverified).</summary>
    public static readonly Guid LegacyServiceUuid = BluetoothUuid.FromShort(0x0D00);

    public const int MinManufacturerPayloadLength = 11;

    /// <summary>
    /// Decodes a manufacturer payload (company id already stripped).
    /// byte8 low nibble = 0.1 °C digit; byte9 bit7 = sign (1 = positive), bits 0-6 = integer °C;
    /// byte10 bits 0-6 = humidity %, bit7 = °F display flag.
    /// </summary>
    public static MeterDataError ParseManufacturerData(ReadOnlySpan<byte> payload, out MeterManufacturerData? data)
    {
        data = null;
        if (payload.Length < MinManufacturerPayloadLength) return MeterDataError.TooShort;

        int decimalDigit = payload[8] & 0x0F;
        bool positive = (payload[9] & 0x80) != 0;
        int integer = payload[9] & 0x7F;
        int humidity = payload[10] & 0x7F;
        bool fahrenheitDisplay = (payload[10] & 0x80) != 0;

        if (decimalDigit == 0 && integer == 0 && humidity == 0) return MeterDataError.AllZero;
        if (humidity == 0) return MeterDataError.HumidityZero;
        if (humidity > 100) return MeterDataError.HumidityOutOfRange;
        if (decimalDigit > 9) return MeterDataError.TemperatureDecimalOutOfRange;

        // integer*10+digit keeps the value exact in tenths before the single division.
        double temperature = (positive ? 1 : -1) * (integer * 10 + decimalDigit) / 10.0;
        data = new MeterManufacturerData(
            MacAddress.FromBytes(payload[..6]),
            temperature,
            humidity,
            fahrenheitDisplay,
            payload.Length,
            payload.ToArray());
        return MeterDataError.None;
    }

    /// <summary>
    /// Decodes service data (UUID stripped). Temperature/humidity in bytes 3-5 of 'T' are deliberately
    /// ignored: readings come only from manufacturer data so that one advertisement = one reading (review D9).
    /// </summary>
    public static bool TryParseServiceData(ReadOnlySpan<byte> payload, out MeterServiceData? data)
    {
        data = null;
        if (payload.Length < 1) return false;
        int? battery = null;
        if (payload.Length >= 3)
        {
            int b = payload[2] & 0x7F;
            if (b <= 100) battery = b;
        }
        data = new MeterServiceData(MeterModels.Normalize(payload[0]), (payload[0] & 0x80) != 0, battery);
        return true;
    }

    /// <summary>Extracts the SwitchBot manufacturer payload and/or service data payload from a report.</summary>
    public static bool TryGetSwitchBotPayloads(BleAdvertisement adv, out byte[]? manufacturer, out byte[]? service)
    {
        adv.ManufacturerData.TryGetValue(CompanyId, out manufacturer);
        if (!adv.ServiceData.TryGetValue(ServiceUuid, out service))
            adv.ServiceData.TryGetValue(LegacyServiceUuid, out service);
        return manufacturer is not null || service is not null;
    }
}
