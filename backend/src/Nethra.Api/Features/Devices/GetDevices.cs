using Microsoft.EntityFrameworkCore;
using Nethra.Infrastructure.Persistence;
using Nethra.Domain;

namespace Nethra.Api.Features.Devices;

public static class GetDevices
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapGet("/devices", HandleAsync).Produces<List<DeviceResponse>>();

    private static async Task<IResult> HandleAsync(TrustStatus? trust, NethraDbContext db, CancellationToken ct)
    {
        // Binding accepts any number for an enum, such as ?trust=9.
        if (trust is { } value && !Enum.IsDefined(value))
            return Results.Problem("The trust status is not valid.", statusCode: StatusCodes.Status400BadRequest);

        var network = await db.GetActiveNetworkAsync(ct);
        if (network is null)
            return Results.Ok(Array.Empty<DeviceResponse>());

        var devices = await db.Devices.AsNoTracking()
            .Where(d => d.NetworkId == network.Id && (trust == null || d.TrustStatus == trust))
            .OrderBy(d => d.FirstSeenAt)
            .ThenBy(d => d.Id)
            .ToListAsync(ct);
        return Results.Ok(devices.Select(d => new DeviceResponse(d, network)));
    }
}
