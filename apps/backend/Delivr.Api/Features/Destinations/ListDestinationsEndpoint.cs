using Delivr.Application.Features.Destinations;

namespace Delivr.Api.Features.Destinations;

public static class ListDestinationsEndpoint
{
  public static RouteHandlerBuilder MapListDestinationsEndpoint(this IEndpointRouteBuilder endpoints) =>
      endpoints.MapGet("/", Handle)
          .WithName("ListDestinations")
          .Produces<DestinationResponse[]>()
          .Produces(StatusCodes.Status401Unauthorized)
          .Produces(StatusCodes.Status404NotFound);

  private static async Task<IResult> Handle(
      Guid projectId, bool includeArchived, ListDestinationsHandler handler, CancellationToken cancellationToken)
  {
    var result = await handler.Handle(
        new ListDestinationsCommand(projectId, includeArchived),
        cancellationToken);
    return result.Match<IResult>(
        destinations => Results.Ok(destinations.Select(DestinationResponse.From)),
        _ => Results.NotFound(),
        _ => Results.Unauthorized());
  }
}
