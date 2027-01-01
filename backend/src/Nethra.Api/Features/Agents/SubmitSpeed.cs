using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nethra.Api.Hubs;
using Nethra.Domain;
using Nethra.Domain.Entities;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.Agents;

public record SubmitSpeedRequest(
    Guid AgentId, int Attempt, DateTimeOffset ObservedAt,
    [Range(0, 1_000_000d)] double DownloadMbps, [Range(0, 1_000_000d)] double UploadMbps, [Range(0, 1_000_000d)] double LatencyMs);

public static class SubmitSpeed
{
    public static void Map(RouteGroupBuilder agents) =>
        agents.MapPost("/jobs/{scanId:guid}/speed", HandleAsync).Produces(StatusCodes.Status204NoContent);

    private static async Task<IResult> HandleAsync(
        Guid scanId, SubmitSpeedRequest request, NethraDbContext db, IHubContext<NetworkHub> hub, TimeProvider clock,
        CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await db.LockScanAsync(scanId, ct) is not { } scan)
            return Results.Problem("The scan does not exist.", statusCode: StatusCodes.Status404NotFound);
        if (JobResults.Refuse(scan, scan.ScanType == ScanType.SpeedTest, request.AgentId, request.Attempt) is { } refusal)
            return refusal;

        // An earlier attempt can have stored its result and failed after that.
        await db.SpeedTests.Where(t => t.ScanId == scan.Id).ExecuteDeleteAsync(ct);
        db.SpeedTests.Add(new SpeedTest
        {
            ScanId = scan.Id,
            MeasuredAt = scan.LimitObservedAt(request.ObservedAt, clock.GetUtcNow()),
            DownloadMbps = request.DownloadMbps,
            UploadMbps = request.UploadMbps,
            LatencyMs = request.LatencyMs,
        });
        scan.StoreResults(deviceCount: null);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await hub.NotifyChangedAsync();
        return Results.NoContent();
    }
}
