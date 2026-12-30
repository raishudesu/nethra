using Nethra.Domain;
using Nethra.Domain.Entities;

namespace Nethra.Api.Features.Agents;

public static class JobResults
{
    /// <summary>Returns the answer for results that must not be stored, or null when they must be.</summary>
    public static IResult? Refuse(Scan scan, bool isServiceResult, Guid agentId, int attempt)
    {
        if (isServiceResult != (scan.ScanType == ScanType.Services))
            return Results.Problem("The scan is of another type.", statusCode: StatusCodes.Status409Conflict);
        if (!scan.IsClaimedBy(agentId, attempt))
            return Results.Problem("This is not the current attempt of the scan.", statusCode: StatusCodes.Status409Conflict);
        if (scan.ResultsAttempt == attempt)
            return Results.NoContent();
        if (scan.Status != ScanStatus.Running)
            return Results.Problem("The scan is not running.", statusCode: StatusCodes.Status409Conflict);

        return null;
    }
}
