using Delivr.Application.Features.Destinations;

namespace Delivr.Api.Features.Destinations;

public static class ArchiveDestinationEndpoint
{
  public static RouteHandlerBuilder MapArchiveDestinationEndpoint(this IEndpointRouteBuilder endpoints) =>
      endpoints.MapDelete("/{destinationId:guid}", Handle)
          .WithName("ArchiveDestination")
          .Produces<DestinationResponse>()
          .Produces(StatusCodes.Status401Unauthorized)
          .Produces(StatusCodes.Status404NotFound);

  private static async Task<IResult> Handle(
      Guid projectId, Guid destinationId, ArchiveDestinationHandler handler, CancellationToken cancellationToken)
  {
    var result = await handler.Handle(
        new ArchiveDestinationCommand(projectId, destinationId),
        cancellationToken);
    return result.Match<IResult>(
        destination => Results.Ok(DestinationResponse.From(destination)),
        _ => Results.NotFound(),
        _ => Results.Unauthorized());
  }
}
