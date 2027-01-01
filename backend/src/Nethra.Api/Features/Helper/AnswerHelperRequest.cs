using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Nethra.Api.Features.WifiPasswords;
using Nethra.Domain;

namespace Nethra.Api.Features.Helper;

public record AnswerHelperRequestRequest(
    HelperOutcome Outcome, [MaxLength(500)] List<SubmittedSavedNetwork>? Networks = null,
    [Base64String, MaxLength(1000)] string? EncryptedPassword = null);

/// <param name="Ssid">Null when the name is not plain text.</param>
public record SubmittedSavedNetwork(Guid Id, SavedNetworkSecurity Security, bool IsHidden, [MaxLength(32)] string? Ssid = null);

public static class AnswerHelperRequest
{
    public static void Map(RouteGroupBuilder helpers) =>
        helpers.MapPost("/requests/{id:guid}/answer", Handle)
            .WithMetadata(new RequestSizeLimitAttribute(256 * 1024))
            .Produces(StatusCodes.Status204NoContent);

    private static IResult Handle(Guid id, AnswerHelperRequestRequest request, WifiHelper helper)
    {
        // The JSON reader does not reject null items in a list.
        if (request.Networks?.Any(n => n is null) == true)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["networks"] = ["A network must not be null."] });

        var networks = request.Networks?.ConvertAll(n => new SavedNetwork(n.Id, AdvertisedText.Clean(n.Ssid), n.Ssid, n.Security, n.IsHidden));
        return helper.TryAnswer(id, new HelperAnswer(request.Outcome, networks, request.EncryptedPassword))
            ? Results.NoContent()
            : Results.Problem("Nobody waits for this answer.", statusCode: StatusCodes.Status409Conflict);
    }
}
