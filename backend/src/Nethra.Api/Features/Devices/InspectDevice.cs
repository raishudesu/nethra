using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Nethra.Infrastructure.Persistence;
using Nethra.Api.Features.Scans;
using Nethra.Api.Hubs;
using Nethra.Domain;
using Nethra.Domain.Entities;

namespace Nethra.Api.Features.Devices;

public static class InspectDevice
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapPost("/devices/{id:guid}/services/inspect", HandleAsync).Produces<ScanResponse>(StatusCodes.Status201Created);

    private static async Task<IResult> HandleAsync(
        Guid id, NethraDbContext db, IHubContext<NetworkHub> hub, IOptions<NethraOptions> options, TimeProvider clock,
        CancellationToken ct)
    {
        if (!options.Value.ServiceInspectionEnabled)
            return Results.Problem("Service inspection is disabled.", statusCode: StatusCodes.Status409Conflict);

        var device = await db.Devices.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id, ct);
        if (device is null)
            return Results.Problem("The device does not exist.", statusCode: StatusCodes.Status404NotFound);

        // A device keeps its last status when its network stops being the active one.
        var network = await db.GetActiveNetworkAsync(ct);
        if (device.Status != DeviceStatus.Online || device.NetworkId != network?.Id)
            return Results.Problem("The device is offline.", statusCode: StatusCodes.Status409Conflict);

        var scan = new Scan
        {
            NetworkId = device.NetworkId, ScanType = ScanType.Services, Trigger = ScanTrigger.Manual, CreatedAt = clock.GetUtcNow(),
            TargetDeviceId = device.Id,
        };
        if (!await db.TryAddScanAsync(scan, ct))
            return Results.Problem("A scan is already active.", statusCode: StatusCodes.Status409Conflict);

        await hub.NotifyChangedAsync();
        return Results.Created($"/api/v1/scans/{scan.Id}", new ScanResponse(scan));
    }
}
