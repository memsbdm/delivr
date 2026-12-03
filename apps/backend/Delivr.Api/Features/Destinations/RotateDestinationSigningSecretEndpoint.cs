using Delivr.Application.Features.Destinations;
using Microsoft.AspNetCore.Mvc;

namespace Delivr.Api.Features.Destinations;

public static class RotateDestinationSigningSecretEndpoint
{
  public sealed record Request(int? OverlapHours = null);
  public sealed record Response(string SigningSecret, DateTimeOffset? PreviousSecretExpiresAt);

  public static RouteHandlerBuilder MapRotateDestinationSigningSecretEndpoint(this IEndpointRouteBuilder endpoints) =>
      endpoints.MapPost("/{destinationId:guid}/rotate-signing-secret", Handle)
          .WithName("RotateDestinationSigningSecret")
          .Produces<Response>()
          .ProducesValidationProblem()
          .ProducesProblem(StatusCodes.Status409Conflict)
          .Produces(StatusCodes.Status401Unauthorized)
          .Produces(StatusCodes.Status404NotFound);

  private static async Task<IResult> Handle(Guid projectId, Guid destinationId, Request body,
      RotateDestinationSigningSecretHandler handler, HttpResponse response, CancellationToken cancellationToken)
  {
    response.Headers.CacheControl = "no-store";
    var result = await handler.Handle(projectId, destinationId, body.OverlapHours, cancellationToken);
    return result.Match<IResult>(
        rotated => Results.Ok(new Response(rotated.SigningSecret, rotated.PreviousSecretExpiresAt)),
        _ => Results.NotFound(),
        _ => Results.Conflict(new ProblemDetails { Title = "Destination is archived.", Status = 409 }),
        (InvalidSigningSecretOverlap error) => Results.ValidationProblem(new Dictionary<string, string[]> { ["overlapHours"] = [error.Message] }),
        _ => Results.Unauthorized());
  }
}
