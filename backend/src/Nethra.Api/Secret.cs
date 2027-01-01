using System.Security.Cryptography;
using System.Text;

namespace Nethra.Api;

public static class Secret
{
    /// <summary>Constant time. Hashing gives both sides the same length, so the comparison does not leak the length either.</summary>
    public static bool Matches(string given, string expected) => CryptographicOperations.FixedTimeEquals(Hash(given), Hash(expected));

    /// <summary>For keys and codes that are long and random. A password needs a slow hash instead.</summary>
    public static string ToHash(string key) => Convert.ToHexString(Hash(key));

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
}
