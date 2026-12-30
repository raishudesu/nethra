using Microsoft.AspNetCore.Authentication.Cookies;

namespace Nethra.Api.Features.Auth;

public static class SessionCookie
{
    public const string StampClaim = "stamp";

    public static void Configure(CookieAuthenticationOptions options)
    {
        options.Cookie.Name = "nethra_session";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromDays(7);
        options.SlidingExpiration = true;

        // The default renews only in the second half of the 7 days, which could end a session 3.5 days after its last use.
        options.Events.OnCheckSlidingExpiration = context =>
        {
            context.ShouldRenew = context.ElapsedTime > TimeSpan.FromHours(1);
            return Task.CompletedTask;
        };
        options.Events.OnValidatePrincipal = context =>
        {
            var stamp = context.HttpContext.RequestServices.GetRequiredService<AdminPassword>().Stamp;
            if (context.Principal?.FindFirst(StampClaim)?.Value != stamp)
                context.RejectPrincipal();
            return Task.CompletedTask;
        };
        // The defaults redirect to a login page.
        options.Events.OnRedirectToLogin = context => SetStatus(context.Response, StatusCodes.Status401Unauthorized);
        options.Events.OnRedirectToAccessDenied = context => SetStatus(context.Response, StatusCodes.Status403Forbidden);
    }

    private static Task SetStatus(HttpResponse response, int statusCode)
    {
        response.StatusCode = statusCode;
        return Task.CompletedTask;
    }
}
