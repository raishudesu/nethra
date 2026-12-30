namespace Nethra.Api.Features.Devices;

public static class GetDevice
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapGet("/devices/{id:guid}", DeviceDetailResponse.GetAsync).Produces<DeviceDetailResponse>();
}
