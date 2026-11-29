using Delivr.Application.Features.Sources;
using Microsoft.AspNetCore.Mvc;

namespace Delivr.Api.Features.Sources;

public static class RotateSourceRoutingKeyEndpoint
{
  public sealed record Request(int? OverlapHours);

  public static RouteHandlerBuilder MapRotateSourceRoutingKeyEndpoint(this IEndpointRouteBuilder endpoints) =>
      endpoints.MapPost("/{sourceId:guid}/rotate-routing-key", Handle)
          .WithName("RotateSourceRoutingKey")
          .Produces<SourceResponse>()
          .ProducesValidationProblem()
          .ProducesProblem(StatusCodes.Status409Conflict)
          .Produces(StatusCodes.Status401Unauthorized)
          .Produces(StatusCodes.Status404NotFound);

  private static async Task<IResult> Handle(
      Guid projectId, Guid sourceId, Request body, HttpRequest request,
      RotateSourceRoutingKeyHandler handler, CancellationToken cancellationToken)
  {
    var result = await handler.Handle(projectId, sourceId, body.OverlapHours, cancellationToken);
    return result.Match<IResult>(
        source => Results.Ok(SourceResponse.From(source, request)),
        _ => Results.NotFound(),
        _ => Results.Conflict(new ProblemDetails { Title = "Source is archived.", Detail = "Archived sources cannot rotate routing keys.", Status = 409 }),
        (InvalidOverlapHours error) => Results.ValidationProblem(new Dictionary<string, string[]> { ["overlapHours"] = [error.Message] }),
        _ => Results.Unauthorized());
  }
}
