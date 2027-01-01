using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nethra.Api.Features.Auth;
using Nethra.Api.Hubs;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.WifiPasswords;

/// <param name="AcceptedRisks">The user read the disclaimer and agreed to it.</param>
public record EnableWifiPasswordsRequest([MaxLength(NethraOptions.MaxPasswordLength)] string AdminPassword, bool AcceptedRisks);

/// <param name="PairingCode">Shown once. The installer of the helper asks for it.</param>
public record EnableWifiPasswordsResponse(string PairingCode, DateTimeOffset ExpiresAt);

public static class EnableWifiPasswords
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapPost("/wifi-passwords/enable", HandleAsync)
            .WithMetadata(new RequestSizeLimitAttribute(4096))
            .Produces<EnableWifiPasswordsResponse>();

    /// <summary>Also gives a new code when it is on already. Either way, a helper from before needs to be paired again.</summary>
    private static async Task<IResult> HandleAsync(
        EnableWifiPasswordsRequest request, NethraDbContext db, WifiHelper helper, AdminPassword password, HttpContext context,
        IHubContext<NetworkHub> hub, ILogger<WifiHelper> logger, CancellationToken ct)
    {
        if (!request.AcceptedRisks)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["acceptedRisks"] = ["Read and accept the risks first."] });
        if (PasswordGate.Refuse(context, password, request.AdminPassword) is { } refusal)
            return refusal;

        var settings = await db.Settings.SingleAsync(ct);
        settings.WifiPasswordsEnabled = true;
        settings.WifiHelperKeyHash = null;
        await db.SaveChangesAsync(ct);
        var (code, expiresAt) = helper.CreateCode();
        logger.LogInformation("Saved Wi-Fi passwords turned on. Waiting for a helper.");
        await hub.NotifyChangedAsync();
        return Results.Ok(new EnableWifiPasswordsResponse(code, expiresAt));
    }
}
