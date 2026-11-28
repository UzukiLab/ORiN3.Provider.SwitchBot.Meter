namespace SwitchBot.TestShared;

/// <summary>Hex helpers for test vectors.</summary>
internal static class Hex
{
    public static byte[] Bytes(string hex) => Convert.FromHexString(hex.Replace(" ", "").Replace(":", ""));

    /// <summary>
    /// Splits a captured manufacturer-data AD payload that still starts with the little-endian
    /// company id (e.g. "6909...") into (companyId, payload) the way the OS stacks deliver it.
    /// </summary>
    public static (ushort CompanyId, byte[] Payload) SplitCompany(string hexWithCompanyId)
    {
        var b = Bytes(hexWithCompanyId);
        return ((ushort)(b[0] | (b[1] << 8)), b[2..]);
    }
}
