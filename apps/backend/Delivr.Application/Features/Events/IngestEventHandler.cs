using System.Text;
using Delivr.Application.Abstractions.Persistence;
using OneOf;

namespace Delivr.Application.Features.Events;

public sealed class IngestEventHandler(IEventRepository events, IngressLimits limits)
{
  private static readonly HashSet<string> SafeHeaders = new(StringComparer.OrdinalIgnoreCase)
  {
    "user-agent", "x-event-type", "x-request-id",
  };

  public async Task<OneOf<AcceptedEvent, SourceNotFound, InvalidEvent, Demo.DemoRateLimited>> Handle(IngestEventCommand command, CancellationToken cancellationToken)
  {
    if (command.Body.Length > IngressLimits.MaxBodyBytes) return new InvalidEvent("The body exceeds one mebibyte.");
    if (command.Headers.Count > limits.MaxHeaderCount
        || command.Headers.Sum(header => Encoding.UTF8.GetByteCount(header.Key) + Encoding.UTF8.GetByteCount(header.Value)) > limits.MaxHeaderBytes)
      return new InvalidEvent("Request headers exceed the configured limits.");
    if (command.ContentType.Length > 256) return new InvalidEvent("Content-Type exceeds 256 characters.");
    if (command.IdempotencyKey is { } key && (string.IsNullOrWhiteSpace(key) || Encoding.UTF8.GetByteCount(key) > 256 || key.Any(char.IsControl)))
      return new InvalidEvent("Idempotency-Key must contain 1–256 UTF-8 bytes without control characters.");
    var safeHeaders = command.Headers.Where(header => SafeHeaders.Contains(header.Key))
        .ToDictionary(header => header.Key.ToLowerInvariant(), header => header.Value);
    var result = await events.Ingest(command with { Headers = safeHeaders }, cancellationToken);
    return result.Match<OneOf<AcceptedEvent, SourceNotFound, InvalidEvent, Demo.DemoRateLimited>>(accepted => accepted, missing => missing, limited => limited);
  }
}
