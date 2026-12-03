using Delivr.Application.Features.Events;

namespace Delivr.Api.Features.Events;

public static class ListEventsEndpoint
{
  public static RouteHandlerBuilder MapListEventsEndpoint(this IEndpointRouteBuilder endpoints) =>
      endpoints.MapGet("/", Handle).WithName("ListEvents").Produces<EventPageResponse>()
          .Produces(StatusCodes.Status401Unauthorized).ProducesValidationProblem();

  private static async Task<IResult> Handle(ListEventsHandler handler, CancellationToken cancellationToken,
      Guid? projectId = null, Guid? sourceId = null, Guid? destinationId = null, string? status = null,
      DateTimeOffset? from = null, DateTimeOffset? until = null, int limit = 25, string? cursor = null)
  {
    var result = await handler.Handle(new HistoryFilter(projectId, sourceId, destinationId, status, from, until, limit), cursor, cancellationToken);
    return result.Match<IResult>(page => Results.Ok(new EventPageResponse(page.Items, page.NextCursor)),
        _ => Results.Unauthorized(),
        invalid => Results.ValidationProblem(new Dictionary<string, string[]> { ["filter"] = [invalid.Message] }));
  }
}
