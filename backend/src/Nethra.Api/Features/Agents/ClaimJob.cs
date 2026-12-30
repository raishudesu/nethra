using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nethra.Infrastructure.Persistence;
using Nethra.Api.Hubs;
using Nethra.Domain;
using Nethra.Domain.Entities;

namespace Nethra.Api.Features.Agents;

public record JobResponse(Guid ScanId, ScanType ScanType, string Subnet, int Attempt, int TimeoutSeconds);

public static class ClaimJob
{
    private const int TimeoutSeconds = 180;

    public static void Map(RouteGroupBuilder agents) =>
        agents.MapGet("/jobs/next", HandleAsync).Produces<JobResponse>().Produces(StatusCodes.Status204NoContent);

    private static async Task<IResult> HandleAsync(
        Guid agentId, NethraDbContext db, IHubContext<NetworkHub> hub, TimeProvider clock, CancellationToken ct)
    {
        var agent = await db.Agents.AsNoTracking().SingleOrDefaultAsync(a => a.Id == agentId, ct);
        if (agent is null)
            return Results.Problem("The agent is not registered.", statusCode: StatusCodes.Status404NotFound);

        var scan = await db.Scans.AsNoTracking()
            .Where(s => s.NetworkId == agent.NetworkId && s.Status == ScanStatus.Pending)
            .OrderBy(s => s.CreatedAt)
            .FirstOrDefaultAsync(ct);
        if (scan is null)
            return Results.NoContent();

        // The database checks the status again while it updates the row, so only one concurrent poll can win.
        var now = clock.GetUtcNow();
        var attempt = scan.Attempts + 1;
        var claimed = await db.Scans
            .Where(s => s.Id == scan.Id && s.Status == ScanStatus.Pending && s.Attempts == scan.Attempts)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, ScanStatus.Running)
                .SetProperty(x => x.Attempts, attempt)
                .SetProperty(x => x.AgentId, agentId)
                .SetProperty(x => x.StartedAt, now)
                .SetProperty(x => x.LeaseExpiresAt, now + Scan.LeaseDuration), ct);
        if (claimed == 0)
            return Results.NoContent();

        await hub.NotifyChangedAsync();
        var subnet = await db.Networks.Where(n => n.Id == scan.NetworkId).Select(n => n.Subnet).SingleAsync(ct);
        return Results.Ok(new JobResponse(scan.Id, scan.ScanType, subnet, attempt, TimeoutSeconds));
    }
}
