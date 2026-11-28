using System.Security.Claims;
using Delivr.Application.Abstractions.Persistence;

namespace Delivr.Api.Features.Auth;

public static class GetMeEndpoint
{
  public static RouteHandlerBuilder MapGetMeEndpoint(this IEndpointRouteBuilder endpoints)
  {
    return endpoints.MapGet("/me", Handle).RequireAuthorization();
  }

  private static async Task<IResult> Handle(
      HttpContext httpContext,
      IUserRepository userRepository,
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
      return Results.NotFound();
    }

    return Results.Ok(new { user.Id, Email = user.Email.Value });
  }
}
