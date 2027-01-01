using Microsoft.EntityFrameworkCore;
using Nethra.Api.Features.Tools;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.Agents;

public record ToolRequestResponse(Guid Id, ToolType Type, string Subnet, string Target, DnsRecordType? RecordType);

public static class ClaimTool
{
    public static void Map(RouteGroupBuilder agents) =>
        agents.MapGet("/tools/next", HandleAsync).Produces<ToolRequestResponse>().Produces(StatusCodes.Status204NoContent);

    private static async Task<IResult> HandleAsync(Guid agentId, NethraDbContext db, ToolQueue queue, CancellationToken ct)
    {
        var agent = await db.Agents.AsNoTracking().SingleOrDefaultAsync(a => a.Id == agentId, ct);
        if (agent is null)
            return Results.Problem("The agent is not registered.", statusCode: StatusCodes.Status404NotFound);

        return await queue.ClaimAsync(agentId, agent.NetworkId, ct) is { } run
            ? Results.Ok(new ToolRequestResponse(run.Id, run.Type, run.Subnet, run.Target, run.RecordType))
            : Results.NoContent();
    }
}
