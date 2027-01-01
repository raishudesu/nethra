using System.Security.Cryptography;
using System.Text.Json;

namespace Nethra.WifiHelper;

/// <summary>Where the API is, and the key that it gave this helper.</summary>
internal sealed record Pairing(Uri Api, string Key)
{
    /// <summary>The key must not cross the network unprotected.</summary>
    public static bool IsAllowed(Uri api) => api.Scheme == Uri.UriSchemeHttps || (api.Scheme == Uri.UriSchemeHttp && api.IsLoopback);

    /// <summary>Encrypted by Windows, so that only programs of this Windows user can read it.</summary>
    public void Save(string path) =>
        File.WriteAllBytes(path, ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(this), null, DataProtectionScope.CurrentUser));

    /// <summary>Returns null when there is no usable file.</summary>
    public static Pairing? Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<Pairing>(ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException)
        {
            return null;
        }
    }
}
