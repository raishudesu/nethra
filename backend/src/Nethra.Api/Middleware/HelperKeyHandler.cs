using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Middleware;

/// <summary>For the optional Wi-Fi password helper, which has a key of its own. The agent key does not work here, nor this one there.</summary>
public class HelperKeyHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> schemeOptions, ILoggerFactory loggers, UrlEncoder encoder, NethraDbContext db)
    : AuthenticationHandler<AuthenticationSchemeOptions>(schemeOptions, loggers, encoder)
{
    /// <summary>The name of both the authentication scheme and the policy that accepts only this scheme.</summary>
    public const string Name = "HelperKey";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        // The hash is there only while the feature is on and a helper is paired.
        var hash = (await db.GetSettingsAsync(Context.RequestAborted)).WifiHelperKeyHash;
        return hash is not null && Secret.Matches(Secret.ToHash(Request.Headers["X-Helper-Key"].ToString()), hash)
            ? AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(Name)), Name))
            : AuthenticateResult.Fail("The helper key is missing or wrong.");
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        Results.Problem("The X-Helper-Key header is missing or wrong.", statusCode: StatusCodes.Status401Unauthorized).ExecuteAsync(Context);
}
