using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nethra.Api.Features.WifiPasswords;
using Nethra.Api.Hubs;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.Helper;

public record PairHelperRequest([MaxLength(100)] string Code);

public record PairHelperResponse(string Key);

public static class PairHelper
{
    /// <summary>Open, because the one-time code in the body is the proof.</summary>
    public static void Map(RouteGroupBuilder helpers) =>
        helpers.MapPost("/pair", HandleAsync)
            .AllowAnonymous()
            .WithMetadata(new RequestSizeLimitAttribute(4096))
            .Produces<PairHelperResponse>();

    private static async Task<IResult> HandleAsync(
        PairHelperRequest request, NethraDbContext db, WifiHelper helper, IHubContext<NetworkHub> hub, ILogger<WifiHelper> logger, CancellationToken ct)
    {
        if (!helper.TryUseCode(request.Code))
        {
            logger.LogWarning("A helper used a pairing code that is wrong, used or expired.");
            return Results.Problem("The pairing code is wrong, used or expired. Get a new one in the settings of Nethra.", statusCode: StatusCodes.Status401Unauthorized);
        }

        var key = RandomNumberGenerator.GetHexString(64);
        var hash = Secret.ToHash(key);
        // Nothing is paired when the user turned the feature off in the meantime.
        if (await db.Settings.Where(s => s.WifiPasswordsEnabled).ExecuteUpdateAsync(s => s.SetProperty(x => x.WifiHelperKeyHash, hash), ct) == 0)
            return Results.Problem("Saved Wi-Fi passwords are turned off in the settings of Nethra.", statusCode: StatusCodes.Status401Unauthorized);

        logger.LogInformation("The Wi-Fi password helper is paired.");
        await hub.NotifyChangedAsync();
        return Results.Ok(new PairHelperResponse(key));
    }
}
