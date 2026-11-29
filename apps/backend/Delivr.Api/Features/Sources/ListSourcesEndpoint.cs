using Delivr.Application.Features.Sources;

namespace Delivr.Api.Features.Sources;

public static class ListSourcesEndpoint
{
  public static RouteHandlerBuilder MapListSourcesEndpoint(this IEndpointRouteBuilder endpoints) =>
      endpoints.MapGet("/", Handle)
          .WithName("ListSources")
          .Produces<SourceResponse[]>()
          .Produces(StatusCodes.Status401Unauthorized)
          .Produces(StatusCodes.Status404NotFound);

  private static async Task<IResult> Handle(
      Guid projectId, bool includeArchived, HttpRequest request,
      ListSourcesHandler handler, CancellationToken cancellationToken)
  {
    var result = await handler.Handle(projectId, includeArchived, cancellationToken);
    return result.Match<IResult>(
        sources => Results.Ok(sources.Select(source => SourceResponse.From(source, request))),
        _ => Results.NotFound(),
        _ => Results.Unauthorized());
  }
}
