namespace Nethra.Api.Features.Tools;

public static class GetTool
{
    public static void Map(RouteGroupBuilder api) => api.MapGet("/tools/{id:guid}", Handle).Produces<ToolRunResponse>();

    private static IResult Handle(Guid id, ToolQueue queue) =>
        queue.Find(id) is { } run
            ? Results.Ok(new ToolRunResponse(run))
            : Results.Problem("This result is no longer there. Run the tool again.", statusCode: StatusCodes.Status404NotFound);
}
