namespace Nethra.Api.Middleware;

public static class OriginCheck
{
    /// <summary>
    /// Blocks writes from foreign web pages. CORS alone does not: a browser still sends a "simple" request,
    /// such as a POST without a body, and only hides the response. CORS does not cover WebSockets either.
    /// </summary>
    public static void UseOriginCheck(this WebApplication app, string[] frontendOrigins) =>
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            var isSafe = HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method);
            var origin = request.Headers.Origin.ToString();
            if ((!isSafe || request.Path.StartsWithSegments("/hubs"))
                && origin != ""
                && !frontendOrigins.Contains(origin)
                && origin != $"{request.Scheme}://{request.Host}")
            {
                await Results.Problem("Requests from this origin are not allowed.", statusCode: StatusCodes.Status403Forbidden)
                    .ExecuteAsync(context);
                return;
            }

            await next(context);
        });
}
