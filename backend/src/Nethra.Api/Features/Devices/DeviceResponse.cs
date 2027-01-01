using Microsoft.EntityFrameworkCore;
using Nethra.Domain;
using Nethra.Domain.Entities;
using Nethra.Infrastructure.Identification;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.Devices;

public class DeviceResponse(Device device, Network network)
{
    public Guid Id => device.Id;
    public string MacAddress => device.MacAddress;
    public bool IsRandomizedMac => Domain.MacAddress.IsRandomized(device.MacAddress);
    public string IpAddress => device.IpAddress;
    public string? Hostname => device.Hostname;
    public string? FriendlyName => device.FriendlyName;
    public string? Manufacturer { get; } = FindManufacturer(device);
    public string? DeviceType => device.DeviceType;
    public string? Note => device.Note;
    public List<string> Tags => device.Tags;
    public bool IsGateway => network.IsGateway(device);
    public string? AdvertisedName => device.AdvertisedName;
    public string? Model => device.Model;
    public DetectedType? DetectedType => Detection?.Type;
    public IEnumerable<int> OpenTcpPorts => device.OpenTcpPorts.Order();
    public DeviceStatus Status => device.Status;
    public TrustStatus TrustStatus => device.TrustStatus;
    public DateTimeOffset FirstSeenAt => device.FirstSeenAt;
    public DateTimeOffset LastSeenAt => device.LastSeenAt;

    protected Detection? Detection { get; } = DeviceClassifier.Detect(
        network.IsGateway(device), device.AdvertisedServices, device.Model, device.OpenTcpPorts, FindManufacturer(device));

    private static string? FindManufacturer(Device device) => OuiLookup.Find(device.MacAddress) ?? device.AdvertisedManufacturer;
}

public record DeviceAddressResponse(string IpAddress, DateTimeOffset FirstSeenAt, DateTimeOffset LastSeenAt);

public class DeviceDetailResponse(Device device, Network network) : DeviceResponse(device, network)
{
    public List<DeviceAddressResponse> Addresses { get; } = device.Addresses
        .OrderByDescending(a => a.LastSeenAt)
        .ThenByDescending(a => a.FirstSeenAt)
        .Select(a => new DeviceAddressResponse(a.IpAddress, a.FirstSeenAt, a.LastSeenAt))
        .ToList();

    public List<DiscoverySource> LastDiscoverySources { get; } = device.LastDiscoverySources;
    public string? DetectedTypeReason => Detection?.Reason;
    public List<string> AdvertisedServices { get; } = device.AdvertisedServices;

    /// <summary>Returns the device as a 200, or a 404 when it does not exist.</summary>
    public static async Task<IResult> GetAsync(NethraDbContext db, Guid id, CancellationToken ct)
    {
        var device = await db.Devices.AsNoTracking().Include(d => d.Addresses).SingleOrDefaultAsync(d => d.Id == id, ct);
        if (device is null)
            return Results.Problem("The device does not exist.", statusCode: StatusCodes.Status404NotFound);

        var network = await db.Networks.AsNoTracking().SingleAsync(n => n.Id == device.NetworkId, ct);
        return Results.Ok(new DeviceDetailResponse(device, network));
    }
}

public record DeviceEventResponse(
    Guid Id, Guid DeviceId, string DeviceName, DeviceEventType Type, string? Detail, DateTimeOffset OccurredAt);

public static class DeviceEventQueries
{
    public static Task<List<DeviceEventResponse>> GetLatestAsync(this IQueryable<DeviceEvent> events, int count, CancellationToken ct) =>
        events
            .OrderByDescending(e => e.OccurredAt)
            .ThenByDescending(e => e.Id)
            .Take(count)
            .Select(e => new DeviceEventResponse(
                e.Id, e.DeviceId,
                e.Device.FriendlyName ?? e.Device.AdvertisedName ?? e.Device.Hostname ?? e.Device.MacAddress,
                e.Type, e.Detail, e.OccurredAt))
            .ToListAsync(ct);
}
