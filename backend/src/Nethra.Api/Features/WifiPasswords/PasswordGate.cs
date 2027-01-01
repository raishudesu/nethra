using Nethra.Api.Features.Auth;

namespace Nethra.Api.Features.WifiPasswords;

/// <summary>What turning the feature on and showing a password have in common: a private connection and the admin password again.</summary>
internal static class PasswordGate
{
    public static IResult? Refuse(HttpContext context, AdminPassword password, string given)
    {
        if (!context.Request.IsHttps && context.Request.Host.Host is not ("localhost" or "127.0.0.1"))
            return Results.Problem("This needs the https address of Nethra, or a browser on the PC that runs it.", statusCode: StatusCodes.Status400BadRequest);

        switch (password.Check(given, "Password check for saved Wi-Fi passwords"))
        {
            case PasswordCheck.Blocked:
                context.Response.Headers.RetryAfter = AdminPassword.Window.TotalSeconds.ToString("0");
                return Results.Problem("Too many wrong passwords. Try again in a minute.", statusCode: StatusCodes.Status429TooManyRequests);
            // Not 401, which tells the dashboard that the session ended.
            case PasswordCheck.Wrong:
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["adminPassword"] = ["The Nethra password is wrong."] });
            default:
                return null;
        }
    }
}
