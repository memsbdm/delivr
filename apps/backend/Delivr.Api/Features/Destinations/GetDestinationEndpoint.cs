using Delivr.Application.Features.Destinations;

namespace Delivr.Api.Features.Destinations;

public static class GetDestinationEndpoint
{
  public static RouteHandlerBuilder MapGetDestinationEndpoint(this IEndpointRouteBuilder endpoints) =>
      endpoints.MapGet("/{destinationId:guid}", Handle)
          .WithName("GetDestination")
          .Produces<DestinationResponse>()
          .Produces(StatusCodes.Status401Unauthorized)
          .Produces(StatusCodes.Status404NotFound);

  private static async Task<IResult> Handle(
      Guid projectId, Guid destinationId, GetDestinationHandler handler, CancellationToken cancellationToken)
  {
    var result = await handler.Handle(
        new GetDestinationCommand(projectId, destinationId),
        cancellationToken);
    return result.Match<IResult>(
        destination => Results.Ok(DestinationResponse.From(destination)),
        _ => Results.NotFound(),
        _ => Results.Unauthorized());
  }
}
