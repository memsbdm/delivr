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
    return endpoints.MapPost("/login", Handle)
        .WithName("Login")
        .WithTags("Auth")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesValidationProblem()
        .Produces(StatusCodes.Status401Unauthorized);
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
        (Domain.Entities.User user) => SignIn(user, httpContext),
        (InvalidCredentials _) => Task.FromResult(Results.Unauthorized()),
        (InvalidEmail error) => Task.FromResult(Results.ValidationProblem(
            new Dictionary<string, string[]> { ["email"] = [error.Message] })),
        (InvalidPassword error) => Task.FromResult(Results.ValidationProblem(
            new Dictionary<string, string[]> { ["password"] = [error.Message] })));
  }

  private static async Task<IResult> SignIn(
      Domain.Entities.User user,
      HttpContext httpContext)
  {
    var claims = new[]
    {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
        };
    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
    var principal = new ClaimsPrincipal(identity);

    await httpContext.SignInAsync(
        CookieAuthenticationDefaults.AuthenticationScheme,
        principal,
        new AuthenticationProperties
        {
          IsPersistent = true,
        });

    return Results.NoContent();
  }
}
