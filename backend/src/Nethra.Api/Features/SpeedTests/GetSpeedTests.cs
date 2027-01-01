using Microsoft.EntityFrameworkCore;
using Nethra.Domain;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.SpeedTests;

public record SpeedTestResponse(Guid ScanId, DateTimeOffset MeasuredAt, double DownloadMbps, double UploadMbps, double LatencyMs, ScanTrigger Trigger);

public static class GetSpeedTests
{
    public static void Map(RouteGroupBuilder api) => api.MapGet("/speed-tests", HandleAsync);

    private static Task<List<SpeedTestResponse>> HandleAsync(NethraDbContext db, CancellationToken ct) =>
        db.SpeedTests
            .Join(db.Scans.Where(s => db.Networks.Any(n => n.IsActive && n.Id == s.NetworkId)), t => t.ScanId, s => s.Id, (t, s) => new { t, s.Trigger })
            .OrderByDescending(x => x.t.MeasuredAt)
            .Take(100)
            .Select(x => new SpeedTestResponse(x.t.ScanId, x.t.MeasuredAt, x.t.DownloadMbps, x.t.UploadMbps, x.t.LatencyMs, x.Trigger))
            .ToListAsync(ct);
}
