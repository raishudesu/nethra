using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nethra.Infrastructure.Persistence;
using Nethra.Api.Hubs;
using Nethra.Domain;

namespace Nethra.Api.Features.Devices;

public record UpdateDeviceTrustRequest(TrustStatus TrustStatus);

public static class UpdateDeviceTrust
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapPut("/devices/{id:guid}/trust", HandleAsync).Produces<DeviceDetailResponse>();

    private static async Task<IResult> HandleAsync(
        Guid id, UpdateDeviceTrustRequest request, NethraDbContext db, IHubContext<NetworkHub> hub, TimeProvider clock,
        CancellationToken ct)
    {
        if (await db.Devices.FindAsync([id], ct) is { } device)
        {
            device.SetTrust(request.TrustStatus, clock.GetUtcNow());
            await db.SaveChangesAsync(ct);
            await hub.NotifyChangedAsync();
        }

        return await DeviceDetailResponse.GetAsync(db, id, ct);
    }
}
