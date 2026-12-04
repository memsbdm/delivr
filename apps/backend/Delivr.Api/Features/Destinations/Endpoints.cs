namespace Delivr.Api.Features.Destinations;

public static class Endpoints
{
  public static RouteGroupBuilder MapDestinationEndpoints(this IEndpointRouteBuilder endpoints)
  {
    var destinations = endpoints.MapGroup("/projects/{projectId:guid}/destinations")
        .WithTags("Destinations")
        .RequireAuthorization("Private");
    destinations.MapListDestinationsEndpoint();
    destinations.MapGetDestinationEndpoint();
    destinations.MapCreateDestinationEndpoint();
    destinations.MapUpdateDestinationEndpoint();
    destinations.MapSetDestinationEnabledEndpoint();
    destinations.MapArchiveDestinationEndpoint();
    destinations.MapRotateDestinationSigningSecretEndpoint();
    return destinations;
  }
}
