using Microsoft.EntityFrameworkCore;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.Overview;

/// <summary>One hour. Devices counts each device once, however many scans found it.</summary>
public record ActivityResponse(DateTimeOffset Start, int Scans, int Devices);

public static class GetActivity
{
    private const int Hours = 24;

    public static void Map(RouteGroupBuilder api) => api.MapGet("/activity", HandleAsync);

    private static async Task<List<ActivityResponse>> HandleAsync(NethraDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var from = FirstHour(clock.GetUtcNow(), Hours);
        // A scan that found devices but has no observations is older than the observations, so nothing is known about it.
        var hours = await db.Database.SqlQuery<ActivityResponse>($"""
            SELECT date_bin('1 hour', s."CompletedAt", {from}) AS "Start", count(DISTINCT s."Id")::int AS "Scans",
                count(DISTINCT o."DeviceId")::int AS "Devices"
            FROM "Scans" s JOIN "Networks" n ON n."Id" = s."NetworkId" LEFT JOIN "DeviceObservations" o ON o."ScanId" = s."Id"
            WHERE n."IsActive" AND s."Status" = 'Completed' AND s."ScanType" IN ('Quick', 'Full') AND s."CompletedAt" >= {from}
                AND (s."DeviceCount" = 0 OR o."ScanId" IS NOT NULL)
            GROUP BY 1
            """).ToDictionaryAsync(h => h.Start, ct);
        return [.. Enumerable.Range(0, Hours).Select(i => from.AddHours(i)).Select(h => hours.GetValueOrDefault(h) ?? new(h, 0, 0))];
    }

    /// <summary>The start of the first of a number of whole hours, of which the last contains now.</summary>
    public static DateTimeOffset FirstHour(DateTimeOffset now, int hours) =>
        new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, 0, 0, TimeSpan.Zero).AddHours(1 - hours);
}
