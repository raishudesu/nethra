using Nethra.Api.Features.WifiPasswords;

namespace Nethra.Api.Features.Helper;

public static class ClaimHelperRequest
{
    public static void Map(RouteGroupBuilder helpers) =>
        helpers.MapGet("/requests/next", HandleAsync).Produces<HelperRequest>().Produces(StatusCodes.Status204NoContent);

    private static async Task<IResult> HandleAsync(int protocol, WifiHelper helper, CancellationToken ct) =>
        await helper.ClaimAsync(protocol, ct) is { } request ? Results.Ok(request) : Results.NoContent();
}
