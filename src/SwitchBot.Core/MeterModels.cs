namespace SwitchBot.Core;

/// <summary>
/// Model byte (service data byte0 &amp; 0x7F) to model name (review D7 / M3).
/// Meter family per pySwitchbot adv_parser.py (checked 2026-11-24); only 'T' and 'w' are verified on hardware.
/// </summary>
public static class MeterModels
{
    private static readonly Dictionary<byte, string> Meters = new()
    {
        [(byte)'T'] = "Meter",              // 0x54, MeterTH S1 / WoSensorTH (verified)
        [(byte)'t'] = "Meter",              // 0x74, "add mode" variant (unverified)
        [(byte)'i'] = "MeterPlus",          // 0x69 (unverified)
        [(byte)'I'] = "MeterPlus",          // 0x49 (unverified)
        [(byte)'w'] = "IndoorOutdoorThermoHygrometer", // 0x77, Indoor/Outdoor Thermo-Hygrometer (verified)
        [(byte)'W'] = "IndoorOutdoorThermoHygrometer", // 0x57 (unverified)
        [(byte)'4'] = "MeterPro",           // 0x34 (unverified)
        [0x14] = "MeterPro",                // pySwitchbot also maps b"\x14" (unverified)
        [(byte)'5'] = "MeterProCO2",        // 0x35 (unverified)
        [0x15] = "MeterProCO2",             // pySwitchbot also maps b"\x15" (unverified)
    };

    // Known non-meter SwitchBot products (classification only; used to drop them from discovery).
    private static readonly Dictionary<byte, string> NonMeters = new()
    {
        [(byte)'H'] = "Bot",
        [(byte)'c'] = "Curtain",
        [(byte)'C'] = "Curtain",
        [(byte)'d'] = "ContactSensor",
        [(byte)'D'] = "ContactSensor",
        [(byte)'s'] = "MotionSensor",
        [(byte)'S'] = "MotionSensor",
        [(byte)'r'] = "LightStrip",
        [(byte)'R'] = "LightStrip",
        [(byte)'v'] = "Hub2",
        [(byte)'V'] = "Hub2",
        [(byte)'g'] = "PlugMini",
        [(byte)'G'] = "PlugMini",
        [(byte)'j'] = "PlugMini",
        [(byte)'J'] = "PlugMini",
        [(byte)'u'] = "ColorBulb",
        [(byte)'U'] = "ColorBulb",
        [(byte)'q'] = "CeilingLight",
        [(byte)'Q'] = "CeilingLight",
        [(byte)'n'] = "CeilingLightPro",
        [(byte)'N'] = "CeilingLightPro",
        [(byte)'e'] = "Humidifier",
        [(byte)'E'] = "Humidifier",
        [(byte)'o'] = "Lock",
        [(byte)'O'] = "Lock",
        [(byte)'x'] = "BlindTilt",
        [(byte)'X'] = "BlindTilt",
        [(byte)'y'] = "Keypad",
        [(byte)'Y'] = "Keypad",
        [(byte)'b'] = "Remote",
        [(byte)'B'] = "Remote",
    };

    public static byte Normalize(byte modelByte) => (byte)(modelByte & 0x7F);

    public static bool IsMeter(byte modelByte) => Meters.ContainsKey(Normalize(modelByte));

    public static bool IsKnown(byte modelByte) => IsMeter(modelByte) || NonMeters.ContainsKey(Normalize(modelByte));

    /// <summary>"Meter", "IndoorOutdoorThermoHygrometer", ..., or "Unknown(0xNN)".</summary>
    public static string GetName(byte modelByte)
    {
        var m = Normalize(modelByte);
        if (Meters.TryGetValue(m, out var name)) return name;
        if (NonMeters.TryGetValue(m, out name)) return name;
        return $"Unknown(0x{m:X2})";
    }

    /// <summary>
    /// Passive-only heuristic when no service data (model byte) has been seen yet (仕様書 2.2 / 2.7):
    /// manufacturer payload (without company id) of 11 bytes ('T' family) or 12 bytes ('w') as observed.
    /// The caller must additionally check that the payload's first 6 bytes equal the sender address.
    /// </summary>
    public static bool LooksLikeMeterPayload(int payloadLength) => payloadLength is 11 or 12;
}
