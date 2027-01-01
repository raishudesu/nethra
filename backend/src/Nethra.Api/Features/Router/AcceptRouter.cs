using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nethra.Api.Hubs;
using Nethra.Domain;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.Router;

/// <param name="MacAddress">The router that the user saw, so that one that came after it is not accepted by mistake.</param>
public record AcceptRouterRequest([Required, RegularExpression(MacAddress.Pattern)] string MacAddress);

public static class AcceptRouter
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapPost("/router/accept", HandleAsync).Produces(StatusCodes.Status204NoContent);

    private static async Task<IResult> HandleAsync(
        AcceptRouterRequest request, NethraDbContext db, IHubContext<NetworkHub> hub, CancellationToken ct)
    {
        var network = await db.Networks.SingleOrDefaultAsync(n => n.IsActive, ct);
        if (network?.GatewayMac != request.MacAddress)
            return Results.Problem("The router changed again in the meantime. Check its address first.", statusCode: StatusCodes.Status409Conflict);

        network.AcceptGateway();
        await db.SaveChangesAsync(ct);
        await hub.NotifyChangedAsync();
        return Results.NoContent();
    }
}
