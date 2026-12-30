using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nethra.Infrastructure.Persistence;
using Nethra.Api.Hubs;
using Nethra.Domain;
using Nethra.Domain.Entities;

namespace Nethra.Api.Features.Scans;

public record CreateScanRequest(ScanType ScanType);

public static class CreateScan
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapPost("/scans", HandleAsync).Produces<ScanResponse>(StatusCodes.Status201Created);

    private static async Task<IResult> HandleAsync(
        CreateScanRequest request, NethraDbContext db, IHubContext<NetworkHub> hub, TimeProvider clock, CancellationToken ct)
    {
        if (request.ScanType == ScanType.Services)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["scanType"] = ["A services scan is started from the device."],
            });
        }

        if (await db.GetActiveNetworkAsync(ct) is not { } network)
            return Results.Problem("No network is registered yet.", statusCode: StatusCodes.Status409Conflict);

        var scan = new Scan
        {
            NetworkId = network.Id, ScanType = request.ScanType, Trigger = ScanTrigger.Manual, CreatedAt = clock.GetUtcNow(),
        };
        if (!await db.TryAddScanAsync(scan, ct))
            return Results.Problem("A scan is already active.", statusCode: StatusCodes.Status409Conflict);

        await hub.NotifyChangedAsync();
        return Results.Created($"/api/v1/scans/{scan.Id}", new ScanResponse(scan));
    }
}
