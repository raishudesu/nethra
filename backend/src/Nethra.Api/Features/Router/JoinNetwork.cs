using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nethra.Api.Hubs;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.Router;

/// <param name="NetworkId">The earlier network that is the same home as the active one.</param>
public record JoinNetworkRequest(Guid NetworkId);

public static class JoinNetwork
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapPost("/router/join", HandleAsync).Produces(StatusCodes.Status204NoContent);

    private static async Task<IResult> HandleAsync(
        JoinNetworkRequest request, NethraDbContext db, IHubContext<NetworkHub> hub, TimeProvider clock, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var active = await db.GetActiveNetworkAsync(ct);
        var earlier = await db.Networks.AsNoTracking().SingleOrDefaultAsync(n => n.Id == request.NetworkId, ct);
        if (active is null || earlier is null)
            return Results.Problem("The network does not exist.", statusCode: StatusCodes.Status404NotFound);
        if (earlier.IsActive || earlier.Subnet != active.Subnet)
            return Results.Problem("This is not an earlier network with the same address range.", statusCode: StatusCodes.Status409Conflict);

        var network = await NetworkMerge.MergeAsync(db, active, earlier.Id, clock.GetUtcNow(), ct);
        if (active.GatewayMac is not null)
        {
            network.ObserveGateway(active.GatewayMac);
            network.AcceptGateway();
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await hub.NotifyChangedAsync();
        return Results.NoContent();
    }
}
