using Delivr.Application.Features.Sources;

namespace Delivr.Api.Features.Sources;

public static class ArchiveSourceEndpoint
{
  public static RouteHandlerBuilder MapArchiveSourceEndpoint(this IEndpointRouteBuilder endpoints) =>
      endpoints.MapDelete("/{sourceId:guid}", Handle)
          .WithName("ArchiveSource")
          .Produces<SourceResponse>()
          .Produces(StatusCodes.Status401Unauthorized)
          .Produces(StatusCodes.Status404NotFound);

  private static async Task<IResult> Handle(
      Guid projectId, Guid sourceId, HttpRequest request,
      ArchiveSourceHandler handler, CancellationToken cancellationToken)
  {
    var result = await handler.Handle(projectId, sourceId, cancellationToken);
    return result.Match<IResult>(
        source => Results.Ok(SourceResponse.From(source, request)),
        _ => Results.NotFound(),
        _ => Results.Unauthorized());
  }
}
