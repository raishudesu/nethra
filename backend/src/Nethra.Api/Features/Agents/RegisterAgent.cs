using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nethra.Infrastructure.Persistence;
using Nethra.Api.Hubs;
using Nethra.Domain;
using Nethra.Domain.Entities;

namespace Nethra.Api.Features.Agents;

public record RegisterAgentRequest([Required, MaxLength(200)] string Name, RegisterNetworkRequest Network);

public record RegisterNetworkRequest(
    [Required, MaxLength(200)] string Name,
    string Subnet,
    string GatewayIp,
    [RegularExpression(MacAddress.Pattern)] string? GatewayMac = null);

public record RegisterAgentResponse(Guid AgentId, Guid NetworkId);

public static class RegisterAgent
{
    public static void Map(RouteGroupBuilder agents) =>
        agents.MapPost("/register", HandleAsync).Produces<RegisterAgentResponse>();

    private static async Task<IResult> HandleAsync(
        RegisterAgentRequest request, NethraDbContext db, IHubContext<NetworkHub> hub, TimeProvider clock, CancellationToken ct)
    {
        var (name, subnet, gatewayIp, gatewayMac) = request.Network;
        if (!Subnet.IsValid(subnet))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["network.subnet"] = ["The subnet must be a canonical private IPv4 network with a prefix from /22 to /30."],
            });
        }

        if (!Subnet.Contains(subnet, gatewayIp))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["network.gatewayIp"] = ["The gateway must be an IPv4 address inside the subnet."],
            });
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Registrations run one at a time, so two of them cannot create the same network or both mark one active.
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(1)", ct);

        var network = await FindNetworkAsync(db, subnet, gatewayMac, ct);
        if (network is null)
        {
            network = new Network { Name = name, Subnet = subnet, GatewayIp = gatewayIp };
            db.Networks.Add(network);
        }

        // Runs before SaveChanges because the database allows only one active network.
        await db.Networks.Where(n => n.IsActive && n.Id != network.Id).ExecuteUpdateAsync(n => n.SetProperty(x => x.IsActive, false), ct);
        network.Name = name;
        network.Subnet = subnet;
        network.GatewayIp = gatewayIp;
        // Only a network that knows this router was matched, so there is never a reason for an alert here.
        if (gatewayMac is not null)
            network.ObserveGateway(gatewayMac);
        network.IsActive = true;

        var now = clock.GetUtcNow();
        var agent = await db.Agents.SingleOrDefaultAsync(a => a.Name == request.Name, ct);
        if (agent is null)
        {
            agent = new Agent { Name = request.Name, RegisteredAt = now };
            db.Agents.Add(agent);
        }

        agent.NetworkId = network.Id;
        agent.LastHeartbeatAt = now;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await hub.NotifyChangedAsync();
        return Results.Ok(new RegisterAgentResponse(agent.Id, network.Id));
    }

    // Many homes use the same subnet, so a router that no network knows means a different network. When it is
    // the home with a new router after all, the first scan shows that. See SubmitResults.
    private static async Task<Network?> FindNetworkAsync(NethraDbContext db, string subnet, string? gatewayMac, CancellationToken ct) =>
        gatewayMac is null
            ? await db.Networks.Where(n => n.Subnet == subnet).OrderByDescending(n => n.IsActive).FirstOrDefaultAsync(ct)
            : await db.Networks.OrderByDescending(n => n.GatewayMac == gatewayMac)
                  .FirstOrDefaultAsync(n => n.GatewayMac == gatewayMac || n.AcceptedGatewayMacs.Contains(gatewayMac), ct)
              ?? await db.Networks.FirstOrDefaultAsync(n => n.Subnet == subnet && n.GatewayMac == null, ct);
}
