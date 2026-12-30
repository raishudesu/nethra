using Microsoft.EntityFrameworkCore;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.Scans;

public static class GetScans
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapGet("/scans", HandleAsync).Produces<List<ScanResponse>>();

    private static async Task<IResult> HandleAsync(NethraDbContext db, CancellationToken ct)
    {
        var scans = await db.Scans.AsNoTracking()
            .Where(s => db.Networks.Any(n => n.IsActive && n.Id == s.NetworkId))
            .OrderByDescending(s => s.CreatedAt)
            .Take(100)
            .ToListAsync(ct);
        return Results.Ok(scans.Select(s => new ScanResponse(s)));
    }
}
