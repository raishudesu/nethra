using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.Scans;

public static class GetScan
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapGet("/scans/{id:guid}", HandleAsync).Produces<ScanResponse>();

    private static async Task<IResult> HandleAsync(Guid id, NethraDbContext db, CancellationToken ct) =>
        await db.Scans.FindAsync([id], ct) is { } scan
            ? Results.Ok(new ScanResponse(scan))
            : Results.Problem("The scan does not exist.", statusCode: StatusCodes.Status404NotFound);
}
