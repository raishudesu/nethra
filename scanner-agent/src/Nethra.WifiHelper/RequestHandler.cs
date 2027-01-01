using System.Security.Cryptography;
using System.Text;

namespace Nethra.WifiHelper;

internal enum RequestKind { List, Show }

internal sealed record HelperRequest(Guid Id, RequestKind Kind, Guid? NetworkId = null, string? PublicKey = null);

internal enum Outcome { Done, NoPassword, NotReadable, Enterprise, UnknownNetwork, TooMany, Failed }

internal sealed record ListedNetwork(Guid Id, Security Security, bool IsHidden, string? Ssid);

internal sealed record HelperAnswer(Outcome Outcome, IReadOnlyList<ListedNetwork>? Networks = null, string? EncryptedPassword = null);

/// <summary>Does the only two things that the helper can do. Checks everything itself, because the API could be in the wrong hands.</summary>
/// <param name="onShown">Gets the name of a network whose password leaves this program.</param>
internal sealed class RequestHandler(ISavedNetworks saved, TimeProvider clock, Action<string?> onShown)
{
    internal const int MaxNetworks = 500;

    /// <summary>More than a person needs. Somebody who controls the API can still get them all, but only slowly and with a notification for each.</summary>
    internal const int MaxShownPerHour = 10;

    private readonly Dictionary<ProfileName, Guid> _ids = [];
    private readonly Queue<DateTimeOffset> _shown = new();

    public HelperAnswer Handle(HelperRequest request) => request.Kind switch
    {
        RequestKind.List => List(),
        RequestKind.Show when request is { NetworkId: { } id, PublicKey: { } key } => Show(id, key),
        _ => new HelperAnswer(Outcome.Failed),
    };

    private HelperAnswer List()
    {
        var networks = new List<ListedNetwork>();
        foreach (var name in saved.GetNames().Take(MaxNetworks))
        {
            if (saved.GetProfile(name, withPassword: false) is not { } xml || WifiProfile.Parse(xml) is not { } profile)
                continue;
            if (!_ids.TryGetValue(name, out var id))
                _ids[name] = id = Guid.NewGuid();
            networks.Add(new ListedNetwork(id, profile.Security, profile.IsHidden, profile.Ssid));
        }
        return new HelperAnswer(Outcome.Done, networks);
    }

    private HelperAnswer Show(Guid id, string publicKey)
    {
        var name = _ids.FirstOrDefault(pair => pair.Value == id).Key;
        if (name == default)
            return new HelperAnswer(Outcome.UnknownNetwork);

        var now = clock.GetUtcNow();
        while (_shown.TryPeek(out var oldest) && now - oldest >= TimeSpan.FromHours(1))
            _shown.Dequeue();
        if (_shown.Count >= MaxShownPerHour)
            return new HelperAnswer(Outcome.TooMany);

        using var rsa = ReadKey(publicKey);
        if (rsa is null)
            return new HelperAnswer(Outcome.Failed);
        if (saved.GetProfile(name, withPassword: true) is not { } xml || WifiProfile.Parse(xml) is not { } profile)
            return new HelperAnswer(Outcome.UnknownNetwork);
        if (profile.Security == Security.Enterprise)
            return new HelperAnswer(Outcome.Enterprise);
        if (profile.Password is null)
            return new HelperAnswer(profile.IsPasswordEncrypted ? Outcome.NotReadable : Outcome.NoPassword);

        var password = Encoding.UTF8.GetBytes(profile.Password);
        try
        {
            var encrypted = Convert.ToBase64String(rsa.Encrypt(password, RSAEncryptionPadding.OaepSHA256));
            _shown.Enqueue(now);
            onShown(profile.Ssid);
            return new HelperAnswer(Outcome.Done, EncryptedPassword: encrypted);
        }
        catch (CryptographicException)
        {
            // Longer than any real Wi-Fi password.
            return new HelperAnswer(Outcome.Failed);
        }
    }

    private static RSA? ReadKey(string publicKey)
    {
        var rsa = RSA.Create();
        try
        {
            rsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
            if (rsa.KeySize is >= 2048 and <= 4096)
                return rsa;
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
        }
        rsa.Dispose();
        return null;
    }
}
