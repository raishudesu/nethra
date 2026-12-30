using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Nethra.Infrastructure.Persistence;
using Nethra.Api.Features.Devices;
using Nethra.Api.Features.Scans;
using Nethra.Domain;

namespace Nethra.Api.Features.Overview;

public record NetworkResponse(Guid Id, string Name, string Subnet, string GatewayIp);

public record AgentResponse(Guid Id, string Name, bool Connected, DateTimeOffset LastHeartbeatAt);

public record OverviewResponse(
    int TotalDevices, int OnlineDevices, int OfflineDevices, int UnknownDevices, NetworkResponse? Network, AgentResponse? Agent,
    ScanResponse? ActiveScan, bool ServiceInspectionEnabled, List<DeviceEventResponse> RecentEvents);

public static class GetOverview
{
    public static void Map(RouteGroupBuilder api) => api.MapGet("/overview", HandleAsync);

    private static async Task<OverviewResponse> HandleAsync(
        NethraDbContext db, IOptions<NethraOptions> options, TimeProvider clock, CancellationToken ct)
    {
        if (await db.GetActiveNetworkAsync(ct) is not { } network)
            return new OverviewResponse(0, 0, 0, 0, null, null, null, options.Value.ServiceInspectionEnabled, []);

        var devices = await db.Devices.Where(d => d.NetworkId == network.Id)
            .Select(d => new { d.Status, d.TrustStatus })
            .ToListAsync(ct);
        var agent = await db.Agents.AsNoTracking().Where(a => a.NetworkId == network.Id)
            .OrderByDescending(a => a.LastHeartbeatAt)
            .FirstOrDefaultAsync(ct);
        var scan = await db.Scans.AsNoTracking()
            .SingleOrDefaultAsync(s => s.NetworkId == network.Id && (s.Status == ScanStatus.Pending || s.Status == ScanStatus.Running), ct);
        var online = devices.Count(d => d.Status == DeviceStatus.Online);

        return new OverviewResponse(
            devices.Count,
            online,
            devices.Count - online,
            devices.Count(d => d.TrustStatus == TrustStatus.Unknown),
            new NetworkResponse(network.Id, network.Name, network.Subnet, network.GatewayIp),
            agent is null ? null : new AgentResponse(agent.Id, agent.Name, agent.IsConnected(clock.GetUtcNow()), agent.LastHeartbeatAt),
            scan is null ? null : new ScanResponse(scan),
            options.Value.ServiceInspectionEnabled,
            await db.DeviceEvents.Where(e => e.Device.NetworkId == network.Id).GetLatestAsync(20, ct));
    }
}
