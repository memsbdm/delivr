namespace Delivr.Api.Features.Sources;

public static class Endpoints
{
  public static RouteGroupBuilder MapSourceEndpoints(this IEndpointRouteBuilder endpoints)
  {
    var sources = endpoints.MapGroup("/projects/{projectId:guid}/sources")
        .WithTags("Sources")
        .RequireAuthorization("Private");
    sources.MapListSourcesEndpoint();
    sources.MapCreateSourceEndpoint();
    sources.MapSetSourceEnabledEndpoint();
    sources.MapArchiveSourceEndpoint();
    sources.MapRotateSourceRoutingKeyEndpoint();
    return sources;
  }
}
