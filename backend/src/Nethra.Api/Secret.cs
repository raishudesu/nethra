using System.Security.Cryptography;
using System.Text;

namespace Nethra.Api;

public static class Secret
{
    /// <summary>Constant time. Hashing gives both sides the same length, so the comparison does not leak the length either.</summary>
    public static bool Matches(string given, string expected) => CryptographicOperations.FixedTimeEquals(Hash(given), Hash(expected));

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
}
