using Delivr.Application.Features.Routes;

namespace Delivr.Api.Features.Routes;

public static class RemoveRouteEndpoint
{
  public static RouteHandlerBuilder MapRemoveRoute(this IEndpointRouteBuilder endpoints) =>
      endpoints.MapDelete("/projects/{projectId:guid}/routes/{routeId:guid}", Handle).WithName("RemoveRoute").Produces(204).Produces(404).Produces(401);

  private static async Task<IResult> Handle(Guid projectId, Guid routeId, RemoveRouteHandler handler, CancellationToken cancellationToken)
  {
    var result = await handler.Handle(projectId, routeId, cancellationToken);
    return result.Match<IResult>(_ => Results.NoContent(), _ => Results.NotFound(), _ => Results.Unauthorized());
  }
}
