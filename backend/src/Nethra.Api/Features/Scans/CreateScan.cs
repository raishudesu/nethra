using Microsoft.AspNetCore.SignalR;
using Nethra.Infrastructure.Persistence;
using Nethra.Api.Hubs;
using Nethra.Domain;
using Nethra.Domain.Entities;

namespace Nethra.Api.Features.Scans;

public record CreateScanRequest(ScanType ScanType, List<DiscoverySource>? Sources = null);

public static class CreateScan
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapPost("/scans", HandleAsync).Produces<ScanResponse>(StatusCodes.Status201Created);

    private static async Task<IResult> HandleAsync(
        CreateScanRequest request, NethraDbContext db, IHubContext<NetworkHub> hub, TimeProvider clock, CancellationToken ct)
    {
        if (request.ScanType is not (ScanType.Quick or ScanType.Full))
            return Invalid("scanType", "Only quick and full scans are started here.");
        if (request.Sources is not null && request.ScanType != ScanType.Full)
            return Invalid("sources", "Only a full scan has a choice of sources.");

        // ARP is always used, because only it gives the MAC address that identifies a device.
        List<DiscoverySource>? sources = request.Sources is null ? null : [.. request.Sources.Append(DiscoverySource.Arp).Distinct().Order()];
        if (sources?.Count == Enum.GetValues<DiscoverySource>().Length)
            sources = null;
        return await AddAsync(request.ScanType, sources, db, hub, clock, ct);
    }

    /// <summary>Adds a manual scan of the active network that has no target device.</summary>
    public static async Task<IResult> AddAsync(
        ScanType type, List<DiscoverySource>? sources, NethraDbContext db, IHubContext<NetworkHub> hub, TimeProvider clock,
        CancellationToken ct)
    {
        if (await db.GetActiveNetworkAsync(ct) is not { } network)
            return Results.Problem("No network is registered yet.", statusCode: StatusCodes.Status409Conflict);

        var scan = new Scan
        {
            NetworkId = network.Id, ScanType = type, Trigger = ScanTrigger.Manual, CreatedAt = clock.GetUtcNow(), Sources = sources,
        };
        if (!await db.TryAddScanAsync(scan, ct))
            return Results.Problem("A scan is already active.", statusCode: StatusCodes.Status409Conflict);

        await hub.NotifyChangedAsync();
        return Results.Created($"/api/v1/scans/{scan.Id}", new ScanResponse(scan));
    }

    private static IResult Invalid(string field, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
