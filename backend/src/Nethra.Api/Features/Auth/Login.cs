using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;

namespace Nethra.Api.Features.Auth;

public record LoginRequest([MaxLength(NethraOptions.MaxPasswordLength)] string Password);

public static class Login
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapPost("/auth/login", HandleAsync)
            .AllowAnonymous()
            .WithMetadata(new RequestSizeLimitAttribute(4096))
            .Produces(StatusCodes.Status204NoContent);

    private static async Task<IResult> HandleAsync(LoginRequest request, AdminPassword password, HttpContext context)
    {
        switch (password.Check(request.Password))
        {
            case PasswordCheck.Blocked:
                // The longest possible wait. The built-in limiter does not tell when the oldest failure expires.
                context.Response.Headers.RetryAfter = AdminPassword.Window.TotalSeconds.ToString("0");
                return Results.Problem("Too many failed sign-ins. Try again in a minute.", statusCode: StatusCodes.Status429TooManyRequests);
            case PasswordCheck.Wrong:
                return Results.Problem("The password is wrong.", statusCode: StatusCodes.Status401Unauthorized);
        }

        const string scheme = CookieAuthenticationDefaults.AuthenticationScheme;
        var identity = new ClaimsIdentity([new Claim(SessionCookie.StampClaim, password.Stamp)], scheme);
        await context.SignInAsync(scheme, new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = true });
        return Results.NoContent();
    }
}
