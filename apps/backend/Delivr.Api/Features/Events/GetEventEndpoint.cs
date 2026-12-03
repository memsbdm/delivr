using Delivr.Application.Features.Events;

namespace Delivr.Api.Features.Events;

public static class GetEventEndpoint
{
  public sealed record Response(Guid Id, Guid ProjectId, Guid SourceId, string SourceName,
      DateTimeOffset ReceivedAt, string ContentType, string BodyBase64, IReadOnlyDictionary<string, string> Headers,
      string? IdempotencyKey, IReadOnlyList<DeliverySummary> Deliveries)
  {
    public static Response From(EventDetail detail) => new(detail.Event.Id, detail.ProjectId,
        detail.Event.SourceId, detail.SourceName, detail.Event.ReceivedAt, detail.Event.ContentType,
        Convert.ToBase64String(detail.Event.Body), detail.Event.Headers, detail.Event.IdempotencyKey, detail.Deliveries);
  }

  public static RouteHandlerBuilder MapGetEventEndpoint(this IEndpointRouteBuilder endpoints) =>
      endpoints.MapGet("/{eventId:guid}", Handle).WithName("GetEvent").Produces<Response>()
          .Produces(StatusCodes.Status401Unauthorized).Produces(StatusCodes.Status404NotFound);

  private static async Task<IResult> Handle(Guid eventId, GetEventHandler handler, CancellationToken cancellationToken)
  {
    var result = await handler.Handle(eventId, cancellationToken);
    return result.Match<IResult>(detail => Results.Ok(Response.From(detail)),
        _ => Results.NotFound(), _ => Results.Unauthorized());
  }
}
