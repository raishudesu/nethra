using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Nethra.Infrastructure.Persistence;
using Nethra.Api.Hubs;
using Nethra.Domain;
using Nethra.Domain.Entities;

namespace Nethra.Api.Features.Agents;

public record JobResponse(Guid ScanId, ScanType ScanType, string Subnet, int Attempt, int TimeoutSeconds, JobTarget? Target);

public record JobTarget(string IpAddress, string MacAddress);

public static class ClaimJob
{
    private const int TimeoutSeconds = 180;

    public static void Map(RouteGroupBuilder agents) =>
        agents.MapGet("/jobs/next", HandleAsync).Produces<JobResponse>().Produces(StatusCodes.Status204NoContent);

    private static async Task<IResult> HandleAsync(
        Guid agentId, NethraDbContext db, IHubContext<NetworkHub> hub, IOptions<NethraOptions> options, TimeProvider clock,
        CancellationToken ct)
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

        var now = clock.GetUtcNow();
        var subnet = await db.Networks.Where(n => n.Id == scan.NetworkId).Select(n => n.Subnet).SingleAsync(ct);
        JobTarget? target = null;
        if (scan.ScanType == ScanType.Services)
        {
            // The device, the network and the setting can all have changed since the user asked.
            var device = await db.Devices.AsNoTracking().SingleOrDefaultAsync(d => d.Id == scan.TargetDeviceId, ct);
            if (!options.Value.ServiceInspectionEnabled || device is not { Status: DeviceStatus.Online }
                || !Subnet.Contains(subnet, device.IpAddress))
            {
                await FailPendingAsync(db, scan.Id, now, ct);
                await hub.NotifyChangedAsync();
                return Results.NoContent();
            }

            target = new JobTarget(device.IpAddress, device.MacAddress);
        }

        // The database checks the status again while it updates the row, so only one concurrent poll can win.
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
        return Results.Ok(new JobResponse(scan.Id, scan.ScanType, subnet, attempt, TimeoutSeconds, target));
    }

    private static async Task FailPendingAsync(NethraDbContext db, Guid scanId, DateTimeOffset now, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await db.LockScanAsync(scanId, ct) is { Status: ScanStatus.Pending } scan)
        {
            scan.Fail("The device can no longer be inspected.", now);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
    }
}
