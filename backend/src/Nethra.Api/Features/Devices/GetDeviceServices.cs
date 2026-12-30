using Microsoft.EntityFrameworkCore;
using Nethra.Infrastructure.Persistence;
using Nethra.Domain;

namespace Nethra.Api.Features.Devices;

public record DeviceServiceResponse(int Port, string Protocol, string? ServiceName);

public record DeviceServicesResponse(DateTimeOffset? InspectedAt, List<DeviceServiceResponse> Services);

public static class GetDeviceServices
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapGet("/devices/{id:guid}/services", HandleAsync).Produces<DeviceServicesResponse>();

    private static async Task<IResult> HandleAsync(Guid id, NethraDbContext db, CancellationToken ct)
    {
        var device = await db.Devices.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id, ct);
        if (device is null)
            return Results.Problem("The device does not exist.", statusCode: StatusCodes.Status404NotFound);

        var services = device.OpenTcpPorts.Order().Select(p => new DeviceServiceResponse(p, "Tcp", TcpPorts.FindName(p))).ToList();
        return Results.Ok(new DeviceServicesResponse(device.ServicesInspectedAt, services));
    }
}
