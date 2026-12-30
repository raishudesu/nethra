using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nethra.Infrastructure.Persistence;
using Nethra.Api.Hubs;
using Nethra.Domain;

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
            // A services scan looks at one device only, so it says nothing about the others.
            if (scan.ScanType != ScanType.Services)
            {
                var missed = await db.Devices
                    .Where(d => d.NetworkId == scan.NetworkId && d.Status == DeviceStatus.Online && d.LastSeenScanId != scan.Id)
                    .ToListAsync(ct);
                foreach (var device in missed)
                    device.MissCycle(now);
            }
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await hub.NotifyChangedAsync();
        return Results.NoContent();
    }
}
