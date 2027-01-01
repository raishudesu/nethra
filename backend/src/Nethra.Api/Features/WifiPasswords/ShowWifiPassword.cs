using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Nethra.Api.Features.Auth;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.WifiPasswords;

/// <param name="PublicKey">A new RSA key of the browser for this one answer, as SPKI.</param>
public record ShowWifiPasswordRequest(
    [MaxLength(NethraOptions.MaxPasswordLength)] string AdminPassword, Guid NetworkId, [Base64String, MaxLength(1000)] string PublicKey);

/// <param name="EncryptedPassword">RSA-OAEP with SHA-256. Only the browser that asked can read it. Null unless the outcome is Done.</param>
public record ShowWifiPasswordResponse(HelperOutcome Outcome, string? EncryptedPassword);

public static class ShowWifiPassword
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapPost("/wifi-passwords/show", HandleAsync)
            .WithMetadata(new RequestSizeLimitAttribute(4096))
            .Produces<ShowWifiPasswordResponse>();

    private static async Task<IResult> HandleAsync(
        ShowWifiPasswordRequest request, NethraDbContext db, WifiHelper helper, AdminPassword password, HttpContext context,
        ILogger<WifiHelper> logger, CancellationToken ct)
    {
        if (PasswordGate.Refuse(context, password, request.AdminPassword) is { } refusal)
            return refusal;

        var (answer, problem) = await HelperCall.AskAsync(
            db, helper, new HelperRequest(Guid.NewGuid(), HelperRequestKind.Show, request.NetworkId, request.PublicKey), ct);
        logger.LogInformation("A saved Wi-Fi password was requested: {Outcome}", answer?.Outcome.ToString() ?? "no answer");
        return problem ?? Results.Ok(new ShowWifiPasswordResponse(answer!.Outcome, answer.EncryptedPassword));
    }
}
