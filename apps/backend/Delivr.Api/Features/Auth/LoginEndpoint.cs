using System.Security.Claims;
using Delivr.Application.Features.Auth;
using Delivr.Domain.ValueObjects;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Delivr.Api.Features.Auth;

public static class LoginEndpoint
{
  public sealed record Request(
      string? Email,
      string? Password);

  public static RouteHandlerBuilder MapLoginEndpoint(this IEndpointRouteBuilder endpoints)
  {
    return endpoints.MapPost("/login", Handle);
  }

  private static async Task<IResult> Handle(
      Request request,
      LoginHandler handler,
      HttpContext httpContext,
      CancellationToken cancellationToken)
  {
    var command = new LoginCommand(request.Email, request.Password);
    var result = await handler.Handle(command, cancellationToken);

    return await result.Match<Task<IResult>>(
        (LoginSuccess success) => SignIn(success.User, httpContext),
        (InvalidCredentials _) => Task.FromResult(InvalidCredentialsResponse()),
        (InvalidEmail _) => Task.FromResult(InvalidCredentialsResponse()),
        (InvalidPassword _) => Task.FromResult(InvalidCredentialsResponse()));
  }

  private static async Task<IResult> SignIn(
      Delivr.Domain.Entities.User user,
      HttpContext httpContext)
  {
    var claims = new[]
    {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
        };
    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
    var principal = new ClaimsPrincipal(identity);

    await httpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);

    return Results.Ok();
  }

  private static IResult InvalidCredentialsResponse()
  {
    return Results.Problem(
        statusCode: StatusCodes.Status401Unauthorized,
        title: "Invalid credentials.",
        detail: "The provided email or password is incorrect."
    );
  }
}
