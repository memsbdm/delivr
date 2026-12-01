using Delivr.Application.Features.Destinations;
using Delivr.Domain.ValueObjects;
using Microsoft.AspNetCore.Mvc;

namespace Delivr.Api.Features.Destinations;

public static class UpdateDestinationEndpoint
{
  public sealed record Request(string? Name, string? Url);

  public static RouteHandlerBuilder MapUpdateDestinationEndpoint(this IEndpointRouteBuilder endpoints) =>
      endpoints.MapPut("/{destinationId:guid}", Handle)
          .WithName("UpdateDestination")
          .Produces<DestinationResponse>()
          .ProducesValidationProblem()
          .ProducesProblem(StatusCodes.Status409Conflict)
          .Produces(StatusCodes.Status401Unauthorized)
          .Produces(StatusCodes.Status404NotFound);

  private static async Task<IResult> Handle(
      Guid projectId, Guid destinationId, Request body,
      UpdateDestinationHandler handler, CancellationToken cancellationToken)
  {
    var result = await handler.Handle(
        new UpdateDestinationCommand(projectId, destinationId, body.Name, body.Url),
        cancellationToken);
    return result.Match<IResult>(
        destination => Results.Ok(DestinationResponse.From(destination)),
        (InvalidDestinationName error) => Validation("name", error.Message),
        (InvalidDestinationUrl error) => Validation("url", error.Message),
        _ => Results.NotFound(),
        _ => Results.Conflict(new ProblemDetails
        {
          Title = "Destination is archived.",
          Detail = "Archived destinations cannot be changed.",
          Status = StatusCodes.Status409Conflict,
        }),
        _ => Results.Unauthorized());
  }

  private static IResult Validation(string field, string message) =>
      Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
