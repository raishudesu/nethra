using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nethra.Infrastructure.Persistence;
using Microsoft.Extensions.Options;
using Nethra.Api.Hubs;
using Nethra.Domain;
using Nethra.Domain.Entities;

namespace Nethra.Api.Features.Monitoring;

/// <summary>Ends expired leases, reports agent connectivity changes and creates the scheduled scans.</summary>
public class NetworkMonitor(
    IServiceScopeFactory scopes, IHubContext<NetworkHub> hub, IOptions<NethraOptions> options, TimeProvider clock,
    ILogger<NetworkMonitor> logger) : BackgroundService
{
    private bool? _agentConnected;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                // The database can be away for a moment. An unhandled exception here would stop the whole API.
                logger.LogError(e, "Network monitoring failed. It runs again in 2 seconds.");
            }
        }
    }

    public async Task RunOnceAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NethraDbContext>();
        var now = clock.GetUtcNow();

        await ExpireLeasesAsync(db, now, ct);

        if (await db.GetActiveNetworkAsync(ct) is not { } network)
            return;

        var agentConnected = await db.Agents
            .AnyAsync(a => a.NetworkId == network.Id && a.LastHeartbeatAt > now - Agent.ConnectedWindow, ct);
        if (agentConnected != _agentConnected)
        {
            _agentConnected = agentConnected;
            await hub.NotifyChangedAsync();
        }

        if (agentConnected)
            await ScheduleScanAsync(db, network.Id, now, ct);
    }

    private async Task ExpireLeasesAsync(NethraDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        var expired = await db.Scans
            .Where(s => s.Status == ScanStatus.Running && s.LeaseExpiresAt <= now)
            .Select(s => s.Id)
            .ToListAsync(ct);
        foreach (var id in expired)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            // Checked again under the lock, because a heartbeat or completion can arrive in between.
            var scan = await db.LockScanAsync(id, ct);
            if (scan is not { Status: ScanStatus.Running } || scan.LeaseExpiresAt > now)
                continue;

            scan.FailAttempt("The agent stopped responding.", now);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            await hub.NotifyChangedAsync();
        }
    }

    private async Task ScheduleScanAsync(NethraDbContext db, Guid networkId, DateTimeOffset now, CancellationToken ct)
    {
        var scans = db.Scans.Where(s => s.NetworkId == networkId);
        if (await scans.AnyAsync(s => s.Status == ScanStatus.Pending || s.Status == ScanStatus.Running, ct))
            return;

        // Any discovery scan counts, manual ones too, and a full scan does everything a quick one does.
        var fullSince = now.AddSeconds(-options.Value.FullScanSeconds);
        var quickSince = now.AddSeconds(-options.Value.QuickScanSeconds);
        ScanType type;
        if (!await scans.AnyAsync(s => s.ScanType == ScanType.Full && s.CreatedAt > fullSince, ct))
            type = ScanType.Full;
        else if (!await scans.AnyAsync(s => s.ScanType != ScanType.Services && s.CreatedAt > quickSince, ct))
            type = ScanType.Quick;
        else
            return;

        // False means a manual scan was created first, which is just as good.
        var scan = new Scan { NetworkId = networkId, ScanType = type, Trigger = ScanTrigger.Scheduled, CreatedAt = now };
        if (await db.TryAddScanAsync(scan, ct))
            await hub.NotifyChangedAsync();
    }
}
