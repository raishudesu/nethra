using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Nethra.Api.Middleware;

public class AgentKeyHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> schemeOptions, ILoggerFactory loggers, UrlEncoder encoder, IOptions<NethraOptions> settings)
    : AuthenticationHandler<AuthenticationSchemeOptions>(schemeOptions, loggers, encoder)
{
    /// <summary>The name of both the authentication scheme and the policy that accepts only this scheme.</summary>
    public const string Name = "AgentKey";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync() =>
        Task.FromResult(Secret.Matches(Request.Headers["X-Agent-Key"].ToString(), settings.Value.AgentApiKey)
            ? AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(Name)), Name))
            : AuthenticateResult.Fail("The agent key is missing or wrong."));

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        Results.Problem("The X-Agent-Key header is missing or wrong.", statusCode: StatusCodes.Status401Unauthorized).ExecuteAsync(Context);
}
