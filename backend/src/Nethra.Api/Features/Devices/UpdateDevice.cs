using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nethra.Infrastructure.Persistence;
using Nethra.Api.Hubs;

namespace Nethra.Api.Features.Devices;

public class UpdateDeviceRequest
{
    // The setters run only for properties in the body, which tells an absent property from a null one.
    [MaxLength(100)]
    public string? FriendlyName { get; set { field = value; HasFriendlyName = true; } }

    [MaxLength(50)]
    public string? DeviceType { get; set { field = value; HasDeviceType = true; } }

    internal bool HasFriendlyName { get; private set; }
    internal bool HasDeviceType { get; private set; }
}

public static class UpdateDevice
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapPatch("/devices/{id:guid}", HandleAsync).Produces<DeviceDetailResponse>();

    private static async Task<IResult> HandleAsync(
        Guid id, UpdateDeviceRequest request, NethraDbContext db, IHubContext<NetworkHub> hub, CancellationToken ct)
    {
        if (await db.Devices.FindAsync([id], ct) is { } device)
        {
            if (request.HasFriendlyName)
                device.FriendlyName = Clean(request.FriendlyName);
            if (request.HasDeviceType)
                device.DeviceType = Clean(request.DeviceType);

            await db.SaveChangesAsync(ct);
            await hub.NotifyChangedAsync();
        }

        return await DeviceDetailResponse.GetAsync(db, id, ct);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
