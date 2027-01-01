using Microsoft.EntityFrameworkCore;
using Nethra.Domain;
using Nethra.Domain.Entities;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.Router;

public static class NetworkMerge
{
    /// <summary>
    /// Moves everything of the active network into an earlier one and makes that the active one. Nothing is lost: the history of
    /// a device that is in both is joined. Must run in a transaction. The caller decides what to do about the router.
    /// </summary>
    public static async Task<Network> MergeAsync(NethraDbContext db, Network from, Guid into, DateTimeOffset now, CancellationToken ct)
    {
        // Scans first, because the agent endpoints lock a scan before anything else. Then registrations and connection samples.
        await db.Database.ExecuteSqlAsync(
            $"""SELECT 1 FROM "Scans" WHERE "NetworkId" IN ({from.Id}, {into}) AND "Status" IN ('Pending', 'Running') ORDER BY "Id" FOR UPDATE""", ct);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(1)", ct);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(2)", ct);

        // A network has one active scan and one open outage at most, and the newer ones stay.
        await db.Scans.Where(s => s.NetworkId == into && (s.Status == ScanStatus.Pending || s.Status == ScanStatus.Running))
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, ScanStatus.Cancelled).SetProperty(x => x.CompletedAt, now).SetProperty(x => x.LeaseExpiresAt, (DateTimeOffset?)null), ct);
        await db.Outages.Where(o => o.NetworkId == into && o.EndedAt == null)
            .ExecuteUpdateAsync(o => o.SetProperty(x => x.EndedAt, x => x.LastFailedAt), ct);

        await db.Database.ExecuteSqlAsync($"""
            UPDATE "Devices" old SET
                "FriendlyName" = COALESCE(old."FriendlyName", new."FriendlyName"),
                "DeviceType" = COALESCE(old."DeviceType", new."DeviceType"),
                "TrustStatus" = CASE WHEN old."TrustStatus" = 'Unknown' THEN new."TrustStatus" ELSE old."TrustStatus" END,
                "Note" = CASE WHEN old."Note" = new."Note" THEN old."Note" ELSE NULLIF(concat_ws(E'\n\n', old."Note", new."Note"), '') END,
                "Tags" = old."Tags" || ARRAY(SELECT t FROM unnest(new."Tags") t WHERE lower(t) NOT IN (SELECT lower(o) FROM unnest(old."Tags") o))
            FROM "Devices" new WHERE old."NetworkId" = {into} AND new."NetworkId" = {from.Id} AND old."MacAddress" = new."MacAddress"
            """, ct);
        (string Table, string Column)[] references =
        [
            ("DeviceAddresses", "DeviceId"), ("DeviceEvents", "DeviceId"), ("DeviceObservations", "DeviceId"), ("Alerts", "DeviceId"), ("Scans", "TargetDeviceId"),
        ];
        foreach (var (table, column) in references)
        {
            var sql = $$"""
                UPDATE "{{table}}" r SET "{{column}}" = old."Id"
                FROM "Devices" new JOIN "Devices" old ON old."MacAddress" = new."MacAddress" AND old."NetworkId" = {0}
                WHERE new."NetworkId" = {1} AND r."{{column}}" = new."Id"
                """;
            await db.Database.ExecuteSqlRawAsync(sql, [into, from.Id], ct);
        }
        await db.Devices.Where(d => d.NetworkId == from.Id && db.Devices.Any(o => o.NetworkId == into && o.MacAddress == d.MacAddress)).ExecuteDeleteAsync(ct);

        await db.Devices.Where(d => d.NetworkId == from.Id).ExecuteUpdateAsync(d => d.SetProperty(x => x.NetworkId, into), ct);
        await db.Scans.Where(s => s.NetworkId == from.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.NetworkId, into), ct);
        await db.Alerts.Where(a => a.NetworkId == from.Id).ExecuteUpdateAsync(a => a.SetProperty(x => x.NetworkId, into), ct);
        await db.ConnectionSamples.Where(s => s.NetworkId == from.Id && db.ConnectionSamples.Any(o => o.NetworkId == into && o.MeasuredAt == s.MeasuredAt))
            .ExecuteDeleteAsync(ct);
        await db.ConnectionSamples.Where(s => s.NetworkId == from.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.NetworkId, into), ct);
        await db.Outages.Where(o => o.NetworkId == from.Id).ExecuteUpdateAsync(o => o.SetProperty(x => x.NetworkId, into), ct);
        await db.Agents.Where(a => a.NetworkId == from.Id).ExecuteUpdateAsync(a => a.SetProperty(x => x.NetworkId, into), ct);

        await db.Networks.Where(n => n.Id == from.Id).ExecuteDeleteAsync(ct);
        await db.Networks.Where(n => n.Id == into).ExecuteUpdateAsync(n => n
            .SetProperty(x => x.Name, from.Name).SetProperty(x => x.GatewayIp, from.GatewayIp).SetProperty(x => x.IsActive, true), ct);
        return await db.Networks.SingleAsync(n => n.Id == into, ct);
    }
}
