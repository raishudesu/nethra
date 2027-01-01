using System.ComponentModel.DataAnnotations;
using System.Net;
using Microsoft.AspNetCore.Mvc;
using Nethra.Api.Features.Tools;

namespace Nethra.Api.Features.Agents;

public record SubmitToolRequest(
    Guid AgentId, UntrustedText? Error = null, [MaxLength(45)] string? Address = null,
    [MaxLength(10)] List<double?>? Pings = null, [MaxLength(30)] List<SubmittedHop>? Hops = null, bool Reached = false,
    [MaxLength(2)] List<SubmittedDnsAnswer>? Dns = null);

public record SubmittedHop([MaxLength(45)] string? Address = null, [Range(0, 60_000d)] double? Ms = null);

public record SubmittedDnsAnswer(
    DnsOutcome Outcome, [MaxLength(20)] List<UntrustedText> Records, [MaxLength(45)] string? Server = null, [Range(0, 60_000d)] double? Ms = null);

public static class SubmitTool
{
    public static void Map(RouteGroupBuilder agents) =>
        agents.MapPost("/tools/{id:guid}/result", Handle)
            .WithMetadata(new RequestSizeLimitAttribute(256 * 1024))
            .Produces(StatusCodes.Status204NoContent);

    private static IResult Handle(Guid id, SubmitToolRequest request, ToolQueue queue)
    {
        var (agentId, error, address, pings, hops, reached, dns) = request;
        // The JSON reader does not reject null items in a list, and the attributes do not look at the items of a list of numbers.
        if (pings?.Any(ms => ms is < 0 or > 60_000) == true || hops?.Any(h => h is null) == true || dns?.Any(d => d?.Records.Any(r => r is null) != false) == true
            || ((string?[])[address, .. hops?.Select(h => h.Address) ?? [], .. dns?.Select(d => d.Server) ?? []]).Any(a => a is not null && !IPAddress.TryParse(a, out _)))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["result"] = ["The result has a value that is not valid."] });

        var result = new ToolResult(address, pings, hops?.ConvertAll(h => new ToolHop(h.Address, h.Ms)), reached,
            dns?.ConvertAll(d => new DnsAnswer(d.Server, d.Outcome, d.Ms, [.. d.Records.Select(r => r.Value).OfType<string>()])));
        return queue.TryFinish(id, agentId, error is null ? null : error.Value ?? "The tool failed.", result)
            ? Results.NoContent()
            : Results.Problem("This request is not running for this agent.", statusCode: StatusCodes.Status409Conflict);
    }
}
