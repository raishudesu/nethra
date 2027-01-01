using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Nethra.Domain;
using Nethra.Domain.Entities;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.Tools;

public record StartToolRequest(ToolType Type, Guid? DeviceId = null, [MaxLength(253)] string? Target = null, DnsRecordType? RecordType = null);

public record ToolRunResponse(
    Guid Id, ToolType Type, string Target, DnsRecordType? RecordType, ToolStatus Status, DateTimeOffset CreatedAt, string? Error, ToolResult? Result)
{
    public ToolRunResponse(ToolRun run)
        : this(run.Id, run.Type, run.Target, run.RecordType, run.Status, run.CreatedAt, run.Error, run.Result) { }
}

public static class StartTool
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapPost("/tools", HandleAsync)
            .WithMetadata(new RequestSizeLimitAttribute(4096))
            .Produces<ToolRunResponse>(StatusCodes.Status201Created);

    private static async Task<IResult> HandleAsync(
        StartToolRequest request, NethraDbContext db, ToolQueue queue, TimeProvider clock, HttpContext context, ILogger<ToolQueue> logger, CancellationToken ct)
    {
        var (type, deviceId, target, recordType) = request;
        if (type == ToolType.WakeOnLan && (deviceId is null || target is not null))
            return Invalid("deviceId", "Wake-on-LAN needs a device and nothing else.");
        if (type == ToolType.DnsLookup && (deviceId is not null || target is null))
            return Invalid("target", "A DNS lookup needs a name.");
        if (type is ToolType.Ping or ToolType.Traceroute && deviceId is null == target is null)
            return Invalid("target", "Give either a device or a host name or IPv4 address.");
        if (type == ToolType.Wifi && (deviceId is not null || target is not null))
            return Invalid("target", "The Wi-Fi view takes no target.");
        if (type == ToolType.DnsLookup != recordType is not null)
            return Invalid("recordType", "A DNS lookup needs a record type, and nothing else has one.");

        if (await db.GetActiveNetworkAsync(ct) is not { } network)
            return Conflict("There is no network yet. Start the scanner agent first.");

        if (deviceId is not null)
        {
            var device = await db.Devices.AsNoTracking().SingleOrDefaultAsync(d => d.Id == deviceId, ct);
            if (device is null)
                return Results.Problem("The device does not exist.", statusCode: StatusCodes.Status404NotFound);
            if (device.NetworkId != network.Id)
                return Conflict("The device is on another network.");
            if (type == ToolType.WakeOnLan && device.Status == DeviceStatus.Online)
                return Conflict("The device is already online.");
            target = type == ToolType.WakeOnLan ? device.MacAddress : device.IpAddress;
        }

        if (type == ToolType.Wifi)
            target = "Wi-Fi adapter";
        if (type == ToolType.DnsLookup && !ToolTarget.IsName(target!))
            return Invalid("target", "This is not a valid name. Use letters without accents, digits, hyphens and dots.");
        if (type is ToolType.Ping or ToolType.Traceroute && !ToolTarget.IsName(target!) && !ToolTarget.IsAllowedAddress(network.Subnet, target!))
            return Invalid("target", $"Use a host name, a public IPv4 address or an address in {network.Subnet}.");

        var now = clock.GetUtcNow();
        if (!await db.Agents.AnyAsync(a => a.NetworkId == network.Id && a.LastHeartbeatAt > now - Agent.ConnectedWindow, ct))
            return Conflict("The scanner agent is disconnected.");

        var run = new ToolRun(Guid.CreateVersion7(), network.Id, network.Subnet, type, target!, recordType, now);
        switch (queue.TryStart(run))
        {
            case ToolStart.Busy:
                return Conflict("Another tool is still running. Try again in a few seconds.");
            case ToolStart.TooMany:
                context.Response.Headers.RetryAfter = ToolQueue.RateWindow.TotalSeconds.ToString("0");
                return Results.Problem("Too many requests. Try again in a minute.", statusCode: StatusCodes.Status429TooManyRequests);
        }

        // The target passed the checks above, so it has no line breaks or other odd characters.
        logger.LogInformation("Tool {Tool} requested for {Target}", type, target);
        return Results.Created($"/api/v1/tools/{run.Id}", new ToolRunResponse(run));
    }

    private static IResult Conflict(string detail) => Results.Problem(detail, statusCode: StatusCodes.Status409Conflict);

    private static IResult Invalid(string field, string error) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [error] });
}
