using Microsoft.EntityFrameworkCore;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.SpeedTests;

public record SpeedTestResponse(Guid ScanId, DateTimeOffset MeasuredAt, double DownloadMbps, double UploadMbps, double LatencyMs);

public static class GetSpeedTests
{
    public static void Map(RouteGroupBuilder api) => api.MapGet("/speed-tests", HandleAsync);

    private static Task<List<SpeedTestResponse>> HandleAsync(NethraDbContext db, CancellationToken ct) =>
        db.SpeedTests
            .Where(t => db.Scans.Any(s => s.Id == t.ScanId && db.Networks.Any(n => n.IsActive && n.Id == s.NetworkId)))
            .OrderByDescending(t => t.MeasuredAt)
            .Take(100)
            .Select(t => new SpeedTestResponse(t.ScanId, t.MeasuredAt, t.DownloadMbps, t.UploadMbps, t.LatencyMs))
            .ToListAsync(ct);
}
