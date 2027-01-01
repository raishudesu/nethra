using Microsoft.EntityFrameworkCore;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.Router;

/// <summary>Another network with the same address range, which is either another place or this home before it got a new router.</summary>
public record EarlierNetworkResponse(Guid Id, string Name, int Devices, int SharedDevices, DateTimeOffset LastSeenAt);

/// <param name="MacAddress">Null when it is not known yet.</param>
public record RouterResponse(
    string IpAddress, string? MacAddress, bool IsAccepted, List<string> AcceptedMacAddresses, List<EarlierNetworkResponse> EarlierNetworks);

public static class GetRouter
{
    public static void Map(RouteGroupBuilder api) => api.MapGet("/router", HandleAsync).Produces<RouterResponse>();

    private static async Task<IResult> HandleAsync(NethraDbContext db, CancellationToken ct)
    {
        if (await db.GetActiveNetworkAsync(ct) is not { } network)
            return Results.Problem("There is no network yet.", statusCode: StatusCodes.Status404NotFound);

        var earlier = await db.Networks
            .Where(n => n.Id != network.Id && n.Subnet == network.Subnet && db.Devices.Any(d => d.NetworkId == n.Id))
            .Select(n => new EarlierNetworkResponse(
                n.Id, n.Name,
                db.Devices.Count(d => d.NetworkId == n.Id),
                db.Devices.Count(d => d.NetworkId == n.Id && db.Devices.Any(c => c.NetworkId == network.Id && c.MacAddress == d.MacAddress)),
                db.Devices.Where(d => d.NetworkId == n.Id).Max(d => d.LastSeenAt)))
            .ToListAsync(ct);
        return Results.Ok(new RouterResponse(
            network.GatewayIp, network.GatewayMac, network.IsGatewayAccepted, network.AcceptedGatewayMacs,
            [.. earlier.OrderByDescending(n => n.LastSeenAt)]));
    }
}
