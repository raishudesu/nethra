using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nethra.Api.Hubs;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.Alerts;

/// <param name="Until">The time of the newest alert the user has seen, so that a later one stays unread.</param>
public record ReadAlertsRequest(DateTimeOffset Until);

public static class ReadAlerts
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapPost("/alerts/read", HandleAsync).Produces(StatusCodes.Status204NoContent);

    private static async Task<IResult> HandleAsync(
        ReadAlertsRequest request, NethraDbContext db, IHubContext<NetworkHub> hub, TimeProvider clock, CancellationToken ct)
    {
        var until = request.Until.ToUniversalTime();
        var now = clock.GetUtcNow();
        await db.Alerts
            .Where(a => a.ReadAt == null && a.CreatedAt <= until && db.Networks.Any(n => n.IsActive && n.Id == a.Device.NetworkId))
            .ExecuteUpdateAsync(a => a.SetProperty(x => x.ReadAt, now), ct);
        await hub.NotifyChangedAsync();
        return Results.NoContent();
    }
}
