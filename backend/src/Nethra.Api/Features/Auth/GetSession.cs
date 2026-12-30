namespace Nethra.Api.Features.Auth;

public static class GetSession
{
    /// <summary>Has nothing to do: without a session the request does not get this far.</summary>
    public static void Map(RouteGroupBuilder api) =>
        api.MapGet("/auth/session", () => Results.NoContent()).Produces(StatusCodes.Status204NoContent);
}
