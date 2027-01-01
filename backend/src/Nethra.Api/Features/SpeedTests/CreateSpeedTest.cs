using Microsoft.AspNetCore.SignalR;
using Nethra.Api.Features.Scans;
using Nethra.Api.Hubs;
using Nethra.Domain;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.SpeedTests;

public static class CreateSpeedTest
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapPost("/speed-tests", HandleAsync).Produces<ScanResponse>(StatusCodes.Status201Created);

    private static Task<IResult> HandleAsync(
        NethraDbContext db, IHubContext<NetworkHub> hub, TimeProvider clock, CancellationToken ct) =>
        CreateScan.AddAsync(ScanType.SpeedTest, null, db, hub, clock, ct);
}
