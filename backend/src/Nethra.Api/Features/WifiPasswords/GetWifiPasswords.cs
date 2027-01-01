using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.WifiPasswords;

/// <param name="Paired">A helper has a key. It can still be stopped or removed.</param>
/// <param name="Connected">The helper runs now.</param>
/// <param name="Outdated">The helper runs, but does not fit this version of the API.</param>
public record WifiPasswordsResponse(bool Enabled, bool Paired, bool Connected, bool Outdated);

public static class GetWifiPasswords
{
    public static void Map(RouteGroupBuilder api) => api.MapGet("/wifi-passwords", HandleAsync);

    private static async Task<WifiPasswordsResponse> HandleAsync(NethraDbContext db, WifiHelper helper, CancellationToken ct)
    {
        var settings = await db.GetSettingsAsync(ct);
        var paired = settings.WifiHelperKeyHash is not null;
        return new(settings.WifiPasswordsEnabled, paired, paired && helper.IsConnected, paired && helper.IsOutdated);
    }
}
