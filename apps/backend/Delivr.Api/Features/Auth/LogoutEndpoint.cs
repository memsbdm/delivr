using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Delivr.Api.Features.Auth;

public static class LogoutEndpoint
{
  public static RouteHandlerBuilder MapLogoutEndpoint(this IEndpointRouteBuilder endpoints)
  {
    return endpoints.MapPost("/logout", (Func<HttpContext, Task<IResult>>)Handle);
  }

  private static async Task<IResult> Handle(HttpContext httpContext)
  {
    await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

    return Results.NoContent();
  }
}
