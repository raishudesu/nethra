using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nethra.Infrastructure.Persistence;
using Nethra.Api.Hubs;
using Nethra.Domain;

namespace Nethra.Api.Features.Agents;

public record SubmitServicesRequest(
    Guid AgentId, int Attempt, DateTimeOffset ObservedAt,
    [RegularExpression(MacAddress.Pattern), Required] string MacAddress,
    [MaxLength(200)] List<int> OpenTcpPorts);

public static class SubmitServices
{
    public static void Map(RouteGroupBuilder agents) =>
        agents.MapPost("/jobs/{scanId:guid}/services", HandleAsync).Produces(StatusCodes.Status204NoContent);

    private static async Task<IResult> HandleAsync(
        Guid scanId, SubmitServicesRequest request, NethraDbContext db, IHubContext<NetworkHub> hub, TimeProvider clock,
        CancellationToken ct)
    {
        var ports = request.OpenTcpPorts;
        if (ports.Any(p => p is < 1 or > 65535) || ports.Distinct().Count() != ports.Count)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["openTcpPorts"] = ["The ports must be distinct and from 1 to 65535."],
            });
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await db.LockScanAsync(scanId, ct) is not { } scan)
            return Results.Problem("The scan does not exist.", statusCode: StatusCodes.Status404NotFound);
        if (JobResults.Refuse(scan, scan.ScanType == ScanType.Services, request.AgentId, request.Attempt) is { } refusal)
            return refusal;

        var device = await db.Devices.SingleAsync(d => d.Id == scan.TargetDeviceId, ct);
        if (device.MacAddress != request.MacAddress)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["macAddress"] = ["The MAC address is not that of the target device."],
            });
        }

        device.StoreServices(ports, scan.LimitObservedAt(request.ObservedAt, clock.GetUtcNow()));
        scan.StoreResults(deviceCount: null);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await hub.NotifyChangedAsync();
        return Results.NoContent();
    }
}
