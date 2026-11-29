namespace Delivr.Api.Features.Auth;

public static class AuthEndpoints
{
  public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder endpoints)
  {
    endpoints.MapLoginEndpoint();
    endpoints.MapLogoutEndpoint();
    endpoints.MapGetMeEndpoint();

    return endpoints;
  }
}
