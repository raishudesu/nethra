using Microsoft.EntityFrameworkCore;
using Nethra.Domain;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.Alerts;

public record AlertResponse(
    Guid Id, Guid? DeviceId, string? DeviceName, string? IpAddress, AlertType Type, string? Detail, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt);

public static class GetAlerts
{
    public static void Map(RouteGroupBuilder api) => api.MapGet("/alerts", HandleAsync);

    private static Task<List<AlertResponse>> HandleAsync(NethraDbContext db, CancellationToken ct) =>
        db.Alerts
            .Where(a => db.Networks.Any(n => n.IsActive && n.Id == a.NetworkId))
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.Id)
            .Take(100)
            .Select(a => new AlertResponse(
                a.Id, a.DeviceId,
                a.Device!.FriendlyName ?? a.Device.AdvertisedName ?? a.Device.Hostname ?? a.Device.MacAddress,
                a.Device.IpAddress, a.Type, a.Detail, a.CreatedAt, a.ReadAt))
            .ToListAsync(ct);
}
