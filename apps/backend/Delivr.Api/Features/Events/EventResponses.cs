using Delivr.Application.Features.Events;

namespace Delivr.Api.Features.Events;

public sealed record EventPageResponse(IReadOnlyList<EventSummary> Items, string? NextCursor);
public sealed record EventDetailResponse(Guid Id, Guid ProjectId, Guid SourceId, string SourceName,
    DateTimeOffset ReceivedAt, string ContentType, string BodyBase64, IReadOnlyDictionary<string, string> Headers,
    string? IdempotencyKey, IReadOnlyList<DeliverySummary> Deliveries)
{
  public static EventDetailResponse From(EventDetail detail) => new(detail.Event.Id, detail.ProjectId,
      detail.Event.SourceId, detail.SourceName, detail.Event.ReceivedAt, detail.Event.ContentType,
      Convert.ToBase64String(detail.Event.Body), detail.Event.Headers, detail.Event.IdempotencyKey, detail.Deliveries);
}
