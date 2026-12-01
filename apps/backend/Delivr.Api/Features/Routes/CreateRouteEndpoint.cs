using Delivr.Application.Features.Routes;
using Microsoft.AspNetCore.Mvc;

namespace Delivr.Api.Features.Routes;

public static class CreateRouteEndpoint
{
  public sealed record Request(Guid SourceId, Guid DestinationId);

  public static RouteHandlerBuilder MapCreateRoute(this IEndpointRouteBuilder endpoints) =>
      endpoints.MapPost("/projects/{projectId:guid}/routes", Handle).WithName("CreateRoute")
          .Produces<RouteResponse>(201).Produces(404).Produces<ProblemDetails>(409).Produces(401);

  private static async Task<IResult> Handle(Guid projectId, Request body, CreateRouteHandler handler, CancellationToken cancellationToken)
  {
    var result = await handler.Handle(new CreateRouteCommand(projectId, body.SourceId, body.DestinationId), cancellationToken);
    return result.Match<IResult>(
        route => Results.Created($"/api/projects/{projectId}/routes/{route.Id}", RouteResponse.From(route)),
        _ => Results.NotFound(),
        _ => Results.NotFound(),
        _ => Results.NotFound(),
        _ => Results.Conflict(new ProblemDetails
        {
          Title = "Route already exists.",
          Detail = "This source is already connected to this destination.",
          Status = StatusCodes.Status409Conflict,
        }),
        _ => Results.Unauthorized());
  }
}
