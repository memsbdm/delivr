using Delivr.Domain.Entities;

namespace Delivr.Application.Features.Events;

public sealed record AcceptedEvent(Guid EventId, bool Duplicate);
public sealed record IngestEventCommand(string RoutingKey, byte[] Body, string ContentType,
    Dictionary<string, string> Headers, string? IdempotencyKey, string ClientAddress = "unknown");
public sealed record HistoryFilter(Guid? ProjectId = null, Guid? SourceId = null, Guid? DestinationId = null,
    string? Status = null, DateTimeOffset? From = null, DateTimeOffset? Until = null, int Limit = 25,
    DateTimeOffset? BeforeTime = null, Guid? BeforeId = null);
public sealed record EventSummary(Guid Id, Guid ProjectId, Guid SourceId, string SourceName,
    DateTimeOffset ReceivedAt, string ContentType, int DeliveryCount);
public sealed record EventPage(IReadOnlyList<EventSummary> Items, string? NextCursor);
public sealed record EventDetail(Event Event, string SourceName, Guid ProjectId,
    IReadOnlyList<DeliverySummary> Deliveries);
public sealed record DeliverySummary(Guid Id, Guid DestinationId, string DestinationName, string Status,
    DateTimeOffset CreatedAt, DateTimeOffset? NextAttemptAt, IReadOnlyList<AttemptSummary> Attempts,
    Guid? ReplayedFromDeliveryId);
public sealed record AttemptSummary(Guid Id, int Number, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt,
    double? DurationMs, int? StatusCode, string Outcome, string? Error,
    IReadOnlyDictionary<string, string> ResponseHeaders, string ResponseExcerptBase64);

public sealed class IngressLimits
{
  public const int MaxBodyBytes = 1024 * 1024;
  public int MaxHeaderCount { get; set; } = 32;
  public int MaxHeaderBytes { get; set; } = 16 * 1024;
}
