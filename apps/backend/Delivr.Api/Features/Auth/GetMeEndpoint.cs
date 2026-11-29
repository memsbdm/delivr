using System.Security.Claims;
using Delivr.Application.Abstractions.Persistence;
using Microsoft.AspNetCore.Mvc;

namespace Delivr.Api.Features.Auth;

public static class GetMeEndpoint
{
  public sealed record Response(
      Guid Id,
      string FullName,
      string Email);

  public static RouteHandlerBuilder MapGetMeEndpoint(this IEndpointRouteBuilder endpoints)
  {
    return endpoints.MapGet("/me", Handle)
        .WithName("GetMe")
        .WithTags("Auth")
        .Produces<Response>()
        .Produces(StatusCodes.Status401Unauthorized)
        .RequireAuthorization();
  }

  private static async Task<IResult> Handle(
      HttpContext httpContext,
      [FromServices] IUserRepository userRepository,
      CancellationToken cancellationToken)
  {
    var userIdClaim = httpContext.User.FindFirst(ClaimTypes.NameIdentifier);

    if (userIdClaim == null || !Guid.TryParse(userIdClaim.Value, out var userId))
    {
      return Results.Unauthorized();
    }

    var user = await userRepository.GetUserById(userId, cancellationToken);

    if (user == null)
    {
      return Results.Unauthorized();
    }

    return Results.Ok(new Response(
        user.Id,
        user.FullName.Value,
        user.Email.Value));
  }
}
