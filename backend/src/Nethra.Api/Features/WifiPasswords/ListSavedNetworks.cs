using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.WifiPasswords;

public static class ListSavedNetworks
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapPost("/wifi-passwords/networks", HandleAsync).Produces<List<SavedNetwork>>();

    private static async Task<IResult> HandleAsync(NethraDbContext db, WifiHelper helper, CancellationToken ct)
    {
        var (answer, problem) = await HelperCall.AskAsync(db, helper, new HelperRequest(Guid.NewGuid(), HelperRequestKind.List), ct);
        return problem ?? (answer!.Networks is { } networks
            ? Results.Ok(networks)
            : Results.Problem("The helper could not read the saved networks.", statusCode: StatusCodes.Status502BadGateway));
    }
}
