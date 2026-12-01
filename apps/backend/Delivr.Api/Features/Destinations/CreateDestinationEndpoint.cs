using Delivr.Application.Features.Destinations;
using Delivr.Domain.ValueObjects;

namespace Delivr.Api.Features.Destinations;

public static class CreateDestinationEndpoint
{
  public sealed record Request(string? Name, string? Url);

  public sealed record Response : DestinationResponse
  {
    public required string SigningSecret { get; init; }

    private Response(DestinationResponse destination)
        : base(destination) { }

    public static Response From(CreatedDestination created)
      => new(DestinationResponse.From(created.Destination))
      {
        SigningSecret = created.SigningSecret,
      };
  }

  public static RouteHandlerBuilder MapCreateDestinationEndpoint(this IEndpointRouteBuilder endpoints) =>
      endpoints.MapPost("/", Handle)
          .WithName("CreateDestination")
          .Produces<Response>(StatusCodes.Status201Created)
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
            Response.From(created)),
        (InvalidDestinationName error) => DestinationValidationResults.From(error),
        (InvalidDestinationUrl error) => DestinationValidationResults.From(error),
        _ => Results.NotFound(),
        _ => Results.Unauthorized());
  }
}
