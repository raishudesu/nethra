using Microsoft.EntityFrameworkCore;
using Nethra.Api.Features.Overview;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.Devices;

/// <summary>One hour: the completed scans, and how many of them found the device.</summary>
public record DeviceActivityResponse(DateTimeOffset Start, int Scans, int Seen);

public static class GetDeviceActivity
{
    private const int Hours = 7 * 24;

    public static void Map(RouteGroupBuilder api) =>
        api.MapGet("/devices/{id:guid}/activity", HandleAsync).Produces<List<DeviceActivityResponse>>();

    private static async Task<IResult> HandleAsync(Guid id, NethraDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var device = await db.Devices.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id, ct);
        if (device is null)
            return Results.Problem("The device does not exist.", statusCode: StatusCodes.Status404NotFound);

        var from = GetActivity.FirstHour(clock.GetUtcNow(), Hours);
        // Leaves out scans from before the device was known, and those from before observations were stored.
        var hours = await db.Database.SqlQuery<DeviceActivityResponse>($"""
            SELECT date_bin('1 hour', s."CompletedAt", {from}) AS "Start", count(*)::int AS "Scans", count(o."ScanId")::int AS "Seen"
            FROM "Scans" s LEFT JOIN "DeviceObservations" o ON o."ScanId" = s."Id" AND o."DeviceId" = {id}
            WHERE s."NetworkId" = {device.NetworkId} AND s."Status" = 'Completed' AND s."ScanType" IN ('Quick', 'Full')
                AND s."CompletedAt" >= {from} AND s."CompletedAt" >= {device.FirstSeenAt}
                AND (s."DeviceCount" = 0 OR EXISTS (SELECT 1 FROM "DeviceObservations" x WHERE x."ScanId" = s."Id"))
            GROUP BY 1
            """).ToDictionaryAsync(h => h.Start, ct);
        return Results.Ok(Enumerable.Range(0, Hours).Select(i => from.AddHours(i))
            .Select(h => hours.GetValueOrDefault(h) ?? new DeviceActivityResponse(h, 0, 0)));
    }
}
