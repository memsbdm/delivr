using Delivr.Application.Features.Auth;
using Delivr.Domain.ValueObjects;

namespace Delivr.Api.Features.Auth;

public static class RegisterEndpoint
{
  public sealed record Request(
      string? Email,
      string? Password);

  public static RouteHandlerBuilder MapRegisterEndpoint(this IEndpointRouteBuilder endpoints)
  {
    return endpoints.MapPost("/register", Handle);
  }

  private static async Task<IResult> Handle(
      Request request,
      RegisterHandler handler,
      CancellationToken cancellationToken)
  {
    var command = new RegisterCommand(request.Email, request.Password);
    var result = await handler.Handle(command, cancellationToken);

    return result.Match<IResult>(
        (RegisterSuccess _) => Results.Created(),
        (EmailAlreadyTaken _) => Results.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "Email is already taken.",
            detail: "The provided email address is already registered."
        ),
        (InvalidEmail error) => Results.ValidationProblem(new Dictionary<string, string[]>
        {
          ["email"] = [error.Message],
        }),
        (InvalidPassword error) => Results.ValidationProblem(new Dictionary<string, string[]>
        {
          ["password"] = [error.Message],
        }));
  }
}
