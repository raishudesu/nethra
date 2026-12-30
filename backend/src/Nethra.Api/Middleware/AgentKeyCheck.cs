using System.Security.Cryptography;
using System.Text;

namespace Nethra.Api.Middleware;

public static class AgentKeyCheck
{
    private sealed class AgentKeyRequired;

    public static RouteGroupBuilder RequireAgentKey(this RouteGroupBuilder group) => group.WithMetadata(new AgentKeyRequired());

    /// <summary>Middleware and not an endpoint filter, because a filter runs only after the body was read.</summary>
    public static void UseAgentKeyCheck(this WebApplication app, string agentApiKey)
    {
        var expected = Hash(agentApiKey);
        app.Use(async (context, next) =>
        {
            if (context.GetEndpoint()?.Metadata.GetMetadata<AgentKeyRequired>() is not null
                && !CryptographicOperations.FixedTimeEquals(Hash(context.Request.Headers["X-Agent-Key"].ToString()), expected))
            {
                await Results.Problem("The X-Agent-Key header is missing or wrong.", statusCode: StatusCodes.Status401Unauthorized)
                    .ExecuteAsync(context);
                return;
            }

            await next(context);
        });
    }

    // Hashing gives both sides the same length, so the comparison does not leak the key length.
    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
}
