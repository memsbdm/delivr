using Delivr.Application.Features.Destinations;
using Delivr.Domain.ValueObjects;

namespace Delivr.Api.Features.Destinations;

public static class CreateDestinationEndpoint
{
  public sealed record Request(string? Name, string? Url);

  public static RouteHandlerBuilder MapCreateDestinationEndpoint(this IEndpointRouteBuilder endpoints) =>
      endpoints.MapPost("/", Handle)
          .WithName("CreateDestination")
          .Produces<CreatedDestinationResponse>(StatusCodes.Status201Created)
          .ProducesValidationProblem()
          .Produces(StatusCodes.Status401Unauthorized)
          .Produces(StatusCodes.Status404NotFound);

  private static async Task<IResult> Handle(
      Guid projectId, Request body, CreateDestinationHandler handler, CancellationToken cancellationToken)
  {
    var result = await handler.Handle(
        new CreateDestinationCommand(projectId, body.Name, body.Url),
        cancellationToken);
    return result.Match<IResult>(
        created => Results.Created(
            $"/api/projects/{projectId}/destinations/{created.Destination.Id}",
            CreatedDestinationResponse.From(created)),
        (InvalidDestinationName error) => Validation("name", error.Message),
        (InvalidDestinationUrl error) => Validation("url", error.Message),
        _ => Results.NotFound(),
        _ => Results.Unauthorized());
  }

  private static IResult Validation(string field, string message) =>
      Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
