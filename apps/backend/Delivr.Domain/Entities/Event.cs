namespace Delivr.Domain.Entities;

public sealed class Event
{
  public Guid Id { get; private set; } = Guid.CreateVersion7();
  public Guid SourceId { get; private set; }
  public Source Source { get; private set; } = null!;
  public DateTimeOffset ReceivedAt { get; private set; }
  public byte[] Body { get; private set; } = [];
  public string ContentType { get; private set; } = null!;
  public Dictionary<string, string> Headers { get; private set; } = [];
  public string? IdempotencyKey { get; private set; }
  public List<Delivery> Deliveries { get; private set; } = [];

  public Event(Guid sourceId, DateTimeOffset receivedAt, byte[] body, string contentType,
      Dictionary<string, string> headers, string? idempotencyKey)
  {
    SourceId = sourceId;
    ReceivedAt = receivedAt;
    Body = body;
    ContentType = contentType;
    Headers = headers;
    IdempotencyKey = idempotencyKey;
  }

  private Event() { }
}
