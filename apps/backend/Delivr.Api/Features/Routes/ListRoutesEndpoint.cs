using Delivr.Application.Features.Routes;

namespace Delivr.Api.Features.Routes;

public static class ListRoutesEndpoint
{
  public static RouteHandlerBuilder MapListRoutes(this IEndpointRouteBuilder endpoints) =>
      endpoints.MapGet("/projects/{projectId:guid}/routes", Handle).WithName("ListRoutes").Produces<RouteResponse[]>().Produces(404).Produces(401);

  private static async Task<IResult> Handle(Guid projectId, ListRoutesHandler handler, CancellationToken cancellationToken)
  {
    var result = await handler.Handle(projectId, cancellationToken);
    return result.Match<IResult>(
        routes => Results.Ok(routes.Select(RouteResponse.From)),
        _ => Results.NotFound(),
        _ => Results.Unauthorized());
  }
}
