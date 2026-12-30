namespace Nethra.Domain;

public static class MacAddress
{
    public const string Pattern = "^[0-9A-F]{2}(:[0-9A-F]{2}){5}$";

    /// <summary>True when the locally administered bit is set, as in the private addresses phones generate.</summary>
    public static bool IsRandomized(string macAddress) =>
        (Convert.ToByte(macAddress[..2], 16) & 0b10) != 0;
}
