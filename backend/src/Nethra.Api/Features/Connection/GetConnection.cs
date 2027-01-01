using Microsoft.EntityFrameworkCore;
using Nethra.Api.Features.Overview;
using Nethra.Domain;
using Nethra.Domain.Entities;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.Connection;

public record LatestConnectionResponse(DateTimeOffset MeasuredAt, double? GatewayMs, double? InternetMs, double? DnsMs, OutageKind? Failure);

/// <summary>One hour: the median latency of the answers, and how many of the samples got none.</summary>
public record ConnectionHourResponse(
    DateTimeOffset Start, int Samples, double? GatewayMs, int GatewayLost, double? InternetMs, int InternetLost, double? DnsMs, int DnsLost);

public record OutageResponse(Guid Id, OutageKind Kind, DateTimeOffset StartedAt, DateTimeOffset? EndedAt);

/// <param name="Latest">Null when there is no recent sample, so the state is not known.</param>
public record ConnectionResponse(
    bool Enabled, LatestConnectionResponse? Latest, List<ConnectionHourResponse> Hours, List<OutageResponse> Outages);

public static class GetConnection
{
    private const int Hours = 24;

    public static void Map(RouteGroupBuilder api) => api.MapGet("/connection", HandleAsync);

    private static async Task<ConnectionResponse> HandleAsync(NethraDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var enabled = (await db.GetSettingsAsync(ct)).ConnectionMonitorEnabled;
        var networkId = (await db.GetActiveNetworkAsync(ct))?.Id;

        var latest = await db.ConnectionSamples.AsNoTracking()
            .Where(s => s.NetworkId == networkId)
            .OrderByDescending(s => s.MeasuredAt)
            .FirstOrDefaultAsync(ct);
        if (latest is not null && now - latest.MeasuredAt > Outage.MaxGap)
            latest = null;

        var from = GetActivity.FirstHour(now, Hours);
        var hours = await db.Database.SqlQuery<ConnectionHourResponse>($"""
            SELECT date_bin('1 hour', "MeasuredAt", {from}) AS "Start", count(*)::int AS "Samples",
                percentile_cont(0.5) WITHIN GROUP (ORDER BY "GatewayMs") AS "GatewayMs", (count(*) - count("GatewayMs"))::int AS "GatewayLost",
                percentile_cont(0.5) WITHIN GROUP (ORDER BY "InternetMs") AS "InternetMs", (count(*) - count("InternetMs"))::int AS "InternetLost",
                percentile_cont(0.5) WITHIN GROUP (ORDER BY "DnsMs") AS "DnsMs", (count(*) - count("DnsMs"))::int AS "DnsLost"
            FROM "ConnectionSamples" WHERE "NetworkId" = {networkId} AND "MeasuredAt" >= {from}
            GROUP BY 1
            """).ToDictionaryAsync(h => h.Start, ct);

        var outages = await db.Outages.AsNoTracking()
            .Where(o => o.NetworkId == networkId)
            .OrderByDescending(o => o.StartedAt)
            .Take(50)
            .ToListAsync(ct);
        return new ConnectionResponse(
            enabled,
            latest is null ? null : new(latest.MeasuredAt, latest.GatewayMs, latest.InternetMs, latest.DnsMs, latest.Failure),
            [.. Enumerable.Range(0, Hours).Select(i => from.AddHours(i))
                .Select(h => hours.GetValueOrDefault(h) ?? new(h, 0, null, 0, null, 0, null, 0))],
            [.. outages.Select(o => new OutageResponse(o.Id, o.Kind, o.StartedAt, o.GetEnd(now)))]);
    }
}
