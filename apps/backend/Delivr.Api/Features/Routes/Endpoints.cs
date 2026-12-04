namespace Delivr.Api.Features.Routes;

public static class Endpoints
{
  public static IEndpointRouteBuilder MapRouteEndpoints(this IEndpointRouteBuilder endpoints)
  {
    endpoints.MapListRoutes().RequireAuthorization("Private");
    endpoints.MapCreateRoute().RequireAuthorization("Private");
    endpoints.MapRemoveRoute().RequireAuthorization("Private");
    return endpoints;
  }
}
