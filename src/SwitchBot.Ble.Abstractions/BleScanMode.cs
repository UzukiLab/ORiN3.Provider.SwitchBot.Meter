namespace SwitchBot.Ble;

/// <summary>Scan mode. Passive: no SCAN_REQ is sent (no scan responses). Active: scan responses are requested.</summary>
public enum BleScanMode
{
    Passive = 0,
    Active = 1,
}
