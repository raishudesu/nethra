using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nethra.Api.Hubs;
using Nethra.Domain;
using Nethra.Domain.Entities;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.Agents;

public record SubmitConnectionRequest(Guid AgentId, [MaxLength(500)] List<MeasuredConnection> Samples);

public record MeasuredConnection(
    DateTimeOffset MeasuredAt, bool GatewaySeen,
    [Range(0, 60_000d)] double? GatewayMs = null, [Range(0, 60_000d)] double? InternetMs = null, [Range(0, 60_000d)] double? DnsMs = null);

public static class SubmitConnection
{
    public static void Map(RouteGroupBuilder agents) =>
        agents.MapPost("/connection", HandleAsync).Produces(StatusCodes.Status204NoContent);

    private static async Task<IResult> HandleAsync(
        SubmitConnectionRequest request, NethraDbContext db, IHubContext<NetworkHub> hub, TimeProvider clock, CancellationToken ct)
    {
        // The JSON reader does not reject null items in a list.
        if (request.Samples.Any(s => s is null))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["samples"] = ["A sample must not be null."] });

        var agent = await db.Agents.AsNoTracking().SingleOrDefaultAsync(a => a.Id == request.AgentId, ct);
        if (agent is null)
            return Results.Problem("The agent is not registered.", statusCode: StatusCodes.Status404NotFound);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // One batch at a time, so two of them cannot both start the same outage.
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(2)", ct);

        var networkId = agent.NetworkId;
        var now = clock.GetUtcNow();
        // A wrong clock must not put samples where the charts and the cleanup never find them.
        // Whole milliseconds, because PostgreSQL stores less than .NET and a repeated sample must get the same key.
        var samples = request.Samples
            .Select(s => new ConnectionSample
            {
                NetworkId = networkId,
                MeasuredAt = DateTimeOffset.FromUnixTimeMilliseconds(s.MeasuredAt.ToUnixTimeMilliseconds()),
                GatewayMs = s.GatewayMs,
                InternetMs = s.InternetMs,
                DnsMs = s.DnsMs,
                GatewaySeen = s.GatewaySeen || s.GatewayMs is not null,
            })
            .Where(s => s.MeasuredAt > now.AddDays(-1) && s.MeasuredAt < now.AddHours(1))
            .DistinctBy(s => s.MeasuredAt)
            .OrderBy(s => s.MeasuredAt)
            .ToList();
        var times = samples.Select(s => s.MeasuredAt).ToList();
        var stored = await db.ConnectionSamples
            .Where(s => s.NetworkId == networkId && times.Contains(s.MeasuredAt))
            .Select(s => s.MeasuredAt)
            .ToListAsync(ct);
        samples.RemoveAll(s => stored.Contains(s.MeasuredAt));
        if (samples.Count == 0)
            return Results.NoContent();

        var open = await db.Outages.SingleOrDefaultAsync(o => o.NetworkId == networkId && o.EndedAt == null, ct);
        var previous = await db.ConnectionSamples.AsNoTracking()
            .Where(s => s.NetworkId == networkId && s.MeasuredAt < samples[0].MeasuredAt)
            .OrderByDescending(s => s.MeasuredAt)
            .Take(2)
            .ToListAsync(ct);
        var kindBefore = open?.Kind;
        var started = Outage.Track(open, previous.AsEnumerable().Reverse(), samples);
        db.ConnectionSamples.AddRange(samples);
        db.Outages.AddRange(started);

        // No alert for an outage that was over before its samples arrived, and none for DNS alone.
        var current = started.LastOrDefault() ?? open;
        var isNews = started.Count > 0 || kindBefore is OutageKind.Dns;
        if (isNews && current is { Kind: not OutageKind.Dns } && current.GetEnd(now) is null)
            db.Alerts.Add(new Alert { NetworkId = networkId, Type = AlertType.InternetDown, CreatedAt = now });

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        // Only for changes of an outage. Every sample would make each dashboard load everything again.
        if (started.Count > 0 || (open is not null && (open.EndedAt is not null || open.Kind != kindBefore)))
            await hub.NotifyChangedAsync();
        return Results.NoContent();
    }
}
