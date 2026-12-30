using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nethra.Infrastructure.Persistence;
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
    [MaxLength(255)] string? Hostname = null);

public static class SubmitResults
{
    public static void Map(RouteGroupBuilder agents) =>
        agents.MapPost("/jobs/{scanId:guid}/results", HandleAsync).Produces(StatusCodes.Status204NoContent);

    private static async Task<IResult> HandleAsync(
        Guid scanId, SubmitResultsRequest request, NethraDbContext db, IHubContext<NetworkHub> hub, TimeProvider clock,
        CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await db.LockScanAsync(scanId, ct) is not { } scan)
            return Results.Problem("The scan does not exist.", statusCode: StatusCodes.Status404NotFound);
        if (!scan.IsClaimedBy(request.AgentId, request.Attempt))
            return Results.Problem("This is not the current attempt of the scan.", statusCode: StatusCodes.Status409Conflict);
        if (scan.ResultsAttempt == request.Attempt)
            return Results.NoContent();
        if (scan.Status != ScanStatus.Running)
            return Results.Problem("The scan is not running.", statusCode: StatusCodes.Status409Conflict);

        var network = await db.Networks.AsNoTracking().SingleAsync(n => n.Id == scan.NetworkId, ct);
        // The JSON reader does not reject null items in a list.
        if (request.Devices.Any(d => d is null || !Subnet.Contains(network.Subnet, d.IpAddress)))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["devices"] = [$"Every device must have an IPv4 address inside {network.Subnet}."],
            });
        }

        // The agent clock can be wrong. Keeping the time inside the scan keeps the history in order.
        var now = clock.GetUtcNow();
        var observedAt = request.ObservedAt.ToUniversalTime();
        observedAt = observedAt > now ? now : observedAt < scan.StartedAt ? scan.StartedAt.Value : observedAt;

        var sightings = request.Devices.GroupBy(d => d.MacAddress).ToList();
        var macAddresses = sightings.Select(s => s.Key).ToList();
        var known = await db.Devices.Include(d => d.Addresses)
            .Where(d => d.NetworkId == network.Id && macAddresses.Contains(d.MacAddress))
            .ToDictionaryAsync(d => d.MacAddress, ct);

        foreach (var sighting in sightings)
        {
            // A router can answer for several addresses. Its gateway address is the useful one to show.
            var ipAddresses = sighting.Select(d => d.IpAddress).Distinct().OrderByDescending(ip => ip == network.GatewayIp).ToList();
            if (!known.TryGetValue(sighting.Key, out var device))
            {
                device = Device.Discover(network.Id, sighting.Key, ipAddresses[0], observedAt);
                db.Devices.Add(device);
            }

            device.Observe(
                scan.Id,
                ipAddresses,
                sighting.Select(d => d.Hostname).FirstOrDefault(h => !string.IsNullOrWhiteSpace(h)),
                sighting.SelectMany(d => d.DiscoverySources).Distinct().Order().ToList(),
                observedAt);
        }

        scan.StoreResults(sightings.Count);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await hub.NotifyChangedAsync();
        return Results.NoContent();
    }
}
