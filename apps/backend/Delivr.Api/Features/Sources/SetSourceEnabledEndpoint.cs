using Delivr.Application.Features.Sources;
using Microsoft.AspNetCore.Mvc;

namespace Delivr.Api.Features.Sources;

public static class SetSourceEnabledEndpoint
{
  public sealed record Request(bool Enabled);

  public static RouteHandlerBuilder MapSetSourceEnabledEndpoint(this IEndpointRouteBuilder endpoints) =>
      endpoints.MapPut("/{sourceId:guid}/enabled", Handle)
          .WithName("SetSourceEnabled")
          .Produces<SourceResponse>()
          .ProducesProblem(StatusCodes.Status409Conflict)
          .Produces(StatusCodes.Status401Unauthorized)
          .Produces(StatusCodes.Status404NotFound);

  private static async Task<IResult> Handle(
      Guid projectId, Guid sourceId, Request body, HttpRequest request,
      SetSourceEnabledHandler handler, CancellationToken cancellationToken)
  {
    var result = await handler.Handle(projectId, sourceId, body.Enabled, cancellationToken);
    return result.Match<IResult>(
        source => Results.Ok(SourceResponse.From(source, request)),
        _ => Results.NotFound(),
        _ => Results.Conflict(new ProblemDetails { Title = "Source is archived.", Detail = "Archived sources cannot be enabled.", Status = 409 }),
        _ => Results.Unauthorized());
  }
}
