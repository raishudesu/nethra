using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nethra.Infrastructure.Persistence;
using Nethra.Api.Hubs;
using Nethra.Domain;
using Nethra.Domain.Entities;

namespace Nethra.Api.Features.Agents;

public record CompleteJobRequest(Guid AgentId, int Attempt, bool Succeeded, string? Error = null);

public static class CompleteJob
{
    public static void Map(RouteGroupBuilder agents) =>
        agents.MapPost("/jobs/{scanId:guid}/complete", HandleAsync).Produces(StatusCodes.Status204NoContent);

    private static async Task<IResult> HandleAsync(
        Guid scanId, CompleteJobRequest request, NethraDbContext db, IHubContext<NetworkHub> hub, TimeProvider clock,
        CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await db.LockScanAsync(scanId, ct) is not { } scan)
            return Results.Problem("The scan does not exist.", statusCode: StatusCodes.Status404NotFound);

        var isCurrent = scan.IsClaimedBy(request.AgentId, request.Attempt);
        if (!isCurrent || scan.Status != ScanStatus.Running)
        {
            // Repeating a success, or reporting failure for an attempt that is already over, changes nothing.
            var isRepeat = request.Succeeded
                ? isCurrent && scan.Status == ScanStatus.Completed
                : request.Attempt < scan.Attempts || (isCurrent && scan.Status != ScanStatus.Completed);
            return isRepeat
                ? Results.NoContent()
                : Results.Problem("This is not the current attempt of a running scan.", statusCode: StatusCodes.Status409Conflict);
        }

        var now = clock.GetUtcNow();
        if (!request.Succeeded)
        {
            scan.FailAttempt(string.IsNullOrWhiteSpace(request.Error) ? "The agent reported a failure." : request.Error, now);
        }
        else if (scan.ResultsAttempt != request.Attempt)
        {
            return Results.Problem("No results are stored for this attempt.", statusCode: StatusCodes.Status409Conflict);
        }
        else
        {
            scan.Complete(now);
            if (scan.IsDiscovery)
            {
                var settings = await db.GetSettingsAsync(ct);
                var missed = await db.Devices
                    .Where(d => d.NetworkId == scan.NetworkId && d.Status == DeviceStatus.Online && d.LastSeenScanId != scan.Id)
                    .ToListAsync(ct);
                foreach (var device in missed)
                    device.MissCycle(now, settings.OfflineThreshold);
                if (settings.GoneAfterHours > 0)
                    await AddGoneAlertsAsync(db, scan, now.AddHours(-settings.GoneAfterHours), now, ct);
            }
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await hub.NotifyChangedAsync();
        return Results.NoContent();
    }

    /// <summary>Runs after a scan that missed them, so time when this PC was off does not make a device look gone.</summary>
    private static async Task AddGoneAlertsAsync(
        NethraDbContext db, Scan scan, DateTimeOffset offlineBefore, DateTimeOffset now, CancellationToken ct)
    {
        var gone = await db.Devices
            .Where(d => d.NetworkId == scan.NetworkId && d.Status == DeviceStatus.Offline && d.TrustStatus == TrustStatus.Trusted
                && d.LastSeenScanId != scan.Id
                && !db.DeviceEvents.Any(e => e.DeviceId == d.Id && e.Type == DeviceEventType.Offline && e.OccurredAt > offlineBefore)
                && !db.Alerts.Any(a => a.DeviceId == d.Id && a.Type == AlertType.DeviceGone && a.CreatedAt > d.LastSeenAt))
            .Select(d => d.Id)
            .ToListAsync(ct);
        db.Alerts.AddRange(gone.Select(id => new Alert { NetworkId = scan.NetworkId, DeviceId = id, Type = AlertType.DeviceGone, CreatedAt = now }));
    }
}
