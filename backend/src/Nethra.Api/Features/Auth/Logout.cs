using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Nethra.Api.Features.Auth;

public static class Logout
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapPost("/auth/logout", (Delegate)HandleAsync).AllowAnonymous().Produces(StatusCodes.Status204NoContent);

    private static async Task<IResult> HandleAsync(HttpContext context)
    {
        await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Results.NoContent();
    }
}
