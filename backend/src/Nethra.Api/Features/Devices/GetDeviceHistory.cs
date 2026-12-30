using Microsoft.EntityFrameworkCore;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.Devices;

public static class GetDeviceHistory
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapGet("/devices/{id:guid}/history", HandleAsync).Produces<List<DeviceEventResponse>>();

    private static async Task<IResult> HandleAsync(Guid id, NethraDbContext db, CancellationToken ct) =>
        await db.Devices.AnyAsync(d => d.Id == id, ct)
            ? Results.Ok(await db.DeviceEvents.Where(e => e.DeviceId == id).GetLatestAsync(200, ct))
            : Results.Problem("The device does not exist.", statusCode: StatusCodes.Status404NotFound);
}
