using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nethra.Infrastructure.Persistence;
using Nethra.Api.Features.Router;
using Nethra.Api.Hubs;
using Nethra.Domain;
using Nethra.Domain.Entities;

namespace Nethra.Api.Features.Agents;

public record SubmitResultsRequest(
    Guid AgentId, int Attempt, DateTimeOffset ObservedAt, [MaxLength(1024)] List<DiscoveredDevice> Devices);

public record DiscoveredDevice(
    [RegularExpression(MacAddress.Pattern), Required] string MacAddress,
    string IpAddress,
    List<DiscoverySource> DiscoverySources,
    [MaxLength(255)] string? Hostname = null,
    AdvertisedData? Advertised = null);

public record AdvertisedData(
    UntrustedText? Name = null, UntrustedText? Model = null, UntrustedText? Manufacturer = null, List<UntrustedText?>? Services = null);

public static class SubmitResults
{
    private const int MaxAdvertisedServices = 50;
    private const int SharedDevicesOfSameHome = 3;

    public static void Map(RouteGroupBuilder agents) =>
        agents.MapPost("/jobs/{scanId:guid}/results", HandleAsync).Produces(StatusCodes.Status204NoContent);

    private static async Task<IResult> HandleAsync(
        Guid scanId, SubmitResultsRequest request, NethraDbContext db, IHubContext<NetworkHub> hub, TimeProvider clock,
        CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await db.LockScanAsync(scanId, ct) is not { } scan)
            return Results.Problem("The scan does not exist.", statusCode: StatusCodes.Status404NotFound);
        if (JobResults.Refuse(scan, scan.IsDiscovery, request.AgentId, request.Attempt) is { } refusal)
            return refusal;

        var network = await db.Networks.SingleAsync(n => n.Id == scan.NetworkId, ct);
        // The JSON reader does not reject null items in a list.
        if (request.Devices.Any(d => d is null || !Subnet.Contains(network.Subnet, d.IpAddress)))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["devices"] = [$"Every device must have an IPv4 address inside {network.Subnet}."],
            });
        }

        var observedAt = scan.LimitObservedAt(request.ObservedAt, clock.GetUtcNow());
        var sightings = request.Devices.GroupBy(d => d.MacAddress).ToList();
        var macAddresses = sightings.Select(s => s.Key).ToList();
        var now = clock.GetUtcNow();
        // Everything is new in the first scan of a network, so that is no reason for alerts.
        var hasBaseline = await db.Devices.AnyAsync(d => d.NetworkId == network.Id, ct);
        var routerMacs = sightings.Where(s => s.Any(d => d.IpAddress == network.GatewayIp)).Select(s => s.Key).ToList();
        if (!hasBaseline && network.IsActive && await FindSameHomeAsync(db, network, macAddresses, ct) is { } home)
        {
            if (routerMacs.Count == 0 && network.GatewayMac is not null)
                routerMacs.Add(network.GatewayMac);
            network = await NetworkMerge.MergeAsync(db, network, home, now, ct);
            hasBaseline = true;
        }
        // While the known router still answers, a second answer for its address is not a change.
        if (routerMacs.Count > 0 && !routerMacs.Contains(network.GatewayMac!) && network.ObserveGateway(routerMacs[0]))
            await AddRouterAlertAsync(db, network, now, ct);

        var known = await db.Devices.Include(d => d.Addresses)
            .Where(d => d.NetworkId == network.Id && macAddresses.Contains(d.MacAddress))
            .ToDictionaryAsync(d => d.MacAddress, ct);

        // An earlier attempt can have stored its results and failed after that.
        await db.DeviceObservations.Where(o => o.ScanId == scan.Id).ExecuteDeleteAsync(ct);

        void AddAlert(Device device, AlertType type) => db.Alerts.Add(new Alert { NetworkId = network.Id, DeviceId = device.Id, Type = type, CreatedAt = now });

        foreach (var sighting in sightings)
        {
            // A router can answer for several addresses. Its gateway address is the useful one to show.
            var ipAddresses = sighting.Select(d => d.IpAddress).Distinct().OrderByDescending(ip => ip == network.GatewayIp).ToList();
            if (!known.TryGetValue(sighting.Key, out var device))
            {
                device = Device.Discover(network.Id, sighting.Key, ipAddresses[0], observedAt);
                db.Devices.Add(device);
                if (hasBaseline)
                    AddAlert(device, AlertType.NewDevice);
            }
            else if (device is { Status: DeviceStatus.Offline, TrustStatus: TrustStatus.Untrusted })
            {
                AddAlert(device, AlertType.UntrustedOnline);
            }

            device.Observe(
                scan.Id,
                ipAddresses,
                sighting.Select(d => d.Hostname).FirstOrDefault(h => !string.IsNullOrWhiteSpace(h)),
                sighting.SelectMany(d => d.DiscoverySources).Distinct().Order().ToList(),
                observedAt);
            StoreAdvertised(device, sighting);
            db.DeviceObservations.Add(new DeviceObservation { ScanId = scan.Id, DeviceId = device.Id, ObservedAt = observedAt });
        }

        scan.StoreResults(sightings.Count);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await hub.NotifyChangedAsync();
        return Results.NoContent();
    }

    /// <summary>
    /// A new router makes the agent register a new network. The devices tell whether it is an earlier one after all.
    /// A small home stays separate until the user says so, because this PC and one more device can also travel together.
    /// </summary>
    private static async Task<Guid?> FindSameHomeAsync(NethraDbContext db, Network network, List<string> macAddresses, CancellationToken ct)
    {
        var best = await db.Networks
            .Where(n => n.Id != network.Id && n.Subnet == network.Subnet)
            .Select(n => new { n.Id, Shared = db.Devices.Count(d => d.NetworkId == n.Id && macAddresses.Contains(d.MacAddress)) })
            .OrderByDescending(n => n.Shared)
            .FirstOrDefaultAsync(ct);
        return best?.Shared >= SharedDevicesOfSameHome ? best.Id : null;
    }

    private static async Task AddRouterAlertAsync(NethraDbContext db, Network network, DateTimeOffset now, CancellationToken ct)
    {
        // Two routers can take turns many times an hour.
        var quietSince = now.AddDays(-1);
        if (!await db.Alerts.AnyAsync(
                a => a.NetworkId == network.Id && a.Type == AlertType.RouterChanged && a.Detail == network.GatewayMac && a.CreatedAt > quietSince, ct))
            db.Alerts.Add(new Alert { NetworkId = network.Id, Type = AlertType.RouterChanged, CreatedAt = now, Detail = network.GatewayMac });
    }

    private static void StoreAdvertised(Device device, IEnumerable<DiscoveredDevice> sighting)
    {
        // The address the dashboard shows goes first, so two that differ do not take turns naming the device.
        var advertised = sighting.OrderByDescending(d => d.IpAddress == device.IpAddress).Select(d => d.Advertised).OfType<AdvertisedData>().ToList();
        device.StoreAdvertised(
            advertised.Select(a => a.Name?.Value).FirstOrDefault(v => v is not null),
            advertised.Select(a => a.Model?.Value).FirstOrDefault(v => v is not null),
            advertised.Select(a => a.Manufacturer?.Value).FirstOrDefault(v => v is not null),
            advertised.SelectMany(a => a.Services ?? []).Select(s => s?.Value).OfType<string>()
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxAdvertisedServices).ToList());
    }
}
