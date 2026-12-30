namespace Nethra.Api.Middleware;

public static class OriginCheck
{
    /// <summary>
    /// Blocks writes from foreign web pages. The SameSite cookie alone does not: it ignores the port, so a page
    /// from another program on the same host counts as the same site.
    /// </summary>
    public static void UseOriginCheck(this WebApplication app) =>
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            var isSafe = HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method);
            var origin = request.Headers.Origin.ToString();
            if ((!isSafe || request.Path.StartsWithSegments("/hubs"))
                && origin != ""
                && origin != $"{request.Scheme}://{request.Host}")
            {
                await Results.Problem("Requests from this origin are not allowed.", statusCode: StatusCodes.Status403Forbidden)
                    .ExecuteAsync(context);
                return;
            }

            await next(context);
        });
}
