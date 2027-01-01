using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nethra.Api.Hubs;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.WifiPasswords;

public static class DisableWifiPasswords
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapPost("/wifi-passwords/disable", HandleAsync).Produces(StatusCodes.Status204NoContent);

    /// <summary>Needs no password, because turning it off only takes access away.</summary>
    private static async Task<IResult> HandleAsync(
        NethraDbContext db, WifiHelper helper, IHubContext<NetworkHub> hub, ILogger<WifiHelper> logger, CancellationToken ct)
    {
        var settings = await db.Settings.SingleAsync(ct);
        settings.WifiPasswordsEnabled = false;
        settings.WifiHelperKeyHash = null;
        await db.SaveChangesAsync(ct);
        helper.Reset();
        logger.LogInformation("Saved Wi-Fi passwords turned off. The key of the helper no longer works.");
        await hub.NotifyChangedAsync();
        return Results.NoContent();
    }
}
