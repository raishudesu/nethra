using Microsoft.EntityFrameworkCore;
using Nethra.Infrastructure.Persistence;
using Nethra.Domain;
using Nethra.Domain.Entities;

namespace Nethra.Api.Features.Agents;

public record HeartbeatRequest(Guid AgentId, Guid? CurrentScanId = null);

/// <param name="ToolRequests">Always true. Tells the agent that this API has tool requests to poll for.</param>
public record HeartbeatResponse(bool CancelCurrentScan, bool MonitorConnection, bool ToolRequests = true);

public static class Heartbeat
{
    public static void Map(RouteGroupBuilder agents) =>
        agents.MapPost("/heartbeat", HandleAsync).Produces<HeartbeatResponse>();

    // Does not notify the dashboards: NetworkMonitor watches connectivity in both directions.
    private static async Task<IResult> HandleAsync(
        HeartbeatRequest request, NethraDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var known = await db.Agents.Where(a => a.Id == request.AgentId)
            .ExecuteUpdateAsync(a => a.SetProperty(x => x.LastHeartbeatAt, now), ct);
        if (known == 0)
            return Results.Problem("The agent is not registered.", statusCode: StatusCodes.Status404NotFound);
        var monitor = (await db.GetSettingsAsync(ct)).ConnectionMonitorEnabled;
        if (request.CurrentScanId is null)
            return Results.Ok(new HeartbeatResponse(false, monitor));

        var renewed = await db.Scans
            .Where(s => s.Id == request.CurrentScanId && s.Status == ScanStatus.Running && s.AgentId == request.AgentId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.LeaseExpiresAt, now + Scan.LeaseDuration), ct);
        return Results.Ok(new HeartbeatResponse(renewed == 0, monitor));
    }
}
