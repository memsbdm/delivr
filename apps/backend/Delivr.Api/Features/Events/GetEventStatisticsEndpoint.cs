using Delivr.Application.Features.Events;

namespace Delivr.Api.Features.Events;

public static class GetEventStatisticsEndpoint
{
  public static RouteHandlerBuilder MapGetEventStatisticsEndpoint(this IEndpointRouteBuilder endpoints) =>
      endpoints.MapGet("/statistics", Handle).WithName("GetEventStatistics").Produces<EventStatistics>()
          .Produces(StatusCodes.Status401Unauthorized).ProducesValidationProblem();

  private static async Task<IResult> Handle(GetEventStatisticsHandler handler, CancellationToken cancellationToken,
      Guid? projectId = null, Guid? sourceId = null, Guid? destinationId = null, string? status = null,
      DateTimeOffset? from = null, DateTimeOffset? until = null)
  {
    var result = await handler.Handle(new(projectId, sourceId, destinationId, status, from, until), cancellationToken);
    return result.Match<IResult>(statistics => Results.Ok(statistics), _ => Results.Unauthorized(),
        invalid => Results.ValidationProblem(new Dictionary<string, string[]> { ["filter"] = [invalid.Message] }));
  }
}
