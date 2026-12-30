using Microsoft.AspNetCore.SignalR;
using Nethra.Api.Hubs;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.Scans;

public static class CancelScan
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapPost("/scans/{id:guid}/cancel", HandleAsync).Produces<ScanResponse>();

    private static async Task<IResult> HandleAsync(
        Guid id, NethraDbContext db, IHubContext<NetworkHub> hub, TimeProvider clock, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await db.LockScanAsync(id, ct) is not { } scan)
            return Results.Problem("The scan does not exist.", statusCode: StatusCodes.Status404NotFound);
        if (!scan.IsActive)
            return Results.Problem("The scan has already finished.", statusCode: StatusCodes.Status409Conflict);

        scan.Cancel(clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await hub.NotifyChangedAsync();
        return Results.Ok(new ScanResponse(scan));
    }
}
