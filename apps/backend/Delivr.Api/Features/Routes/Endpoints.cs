namespace Delivr.Api.Features.Routes;

public static class Endpoints
{
  public static IEndpointRouteBuilder MapRouteEndpoints(this IEndpointRouteBuilder endpoints)
  {
    endpoints.MapListRoutes().RequireAuthorization();
    endpoints.MapCreateRoute().RequireAuthorization();
    endpoints.MapRemoveRoute().RequireAuthorization();
    return endpoints;
  }
}
