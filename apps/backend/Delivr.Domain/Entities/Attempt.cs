namespace Delivr.Domain.Entities;

public sealed class Attempt
{
  public Guid Id { get; private set; } = Guid.CreateVersion7();
  public Guid DeliveryId { get; private set; }
  public int Number { get; private set; }
  public DateTimeOffset StartedAt { get; private set; }
  public DateTimeOffset? FinishedAt { get; private set; }
  public double? DurationMs { get; private set; }
  public int? StatusCode { get; private set; }
  public string Outcome { get; private set; } = "Started";
  public string? Error { get; private set; }
  private Dictionary<string, string> _responseHeaders = [];
  private byte[] _responseExcerpt = [];
  public Dictionary<string, string> ResponseHeaders
  {
    get => new(_responseHeaders);
    private set => _responseHeaders = value;
  }
  public byte[] ResponseExcerpt
  {
    get => _responseExcerpt.ToArray();
    private set => _responseExcerpt = value;
  }

  internal Attempt(Guid deliveryId, int number, DateTimeOffset startedAt)
  {
    DeliveryId = deliveryId;
    Number = number;
    StartedAt = startedAt;
  }

  internal void Finish(DateTimeOffset now, int? statusCode, string? error,
      Dictionary<string, string> headers, byte[] excerpt)
  {
    if (FinishedAt.HasValue) throw new InvalidOperationException("An Attempt can only finish once.");
    FinishedAt = now;
    DurationMs = Math.Max(0, (now - StartedAt).TotalMilliseconds);
    StatusCode = statusCode;
    Outcome = error ?? "Response";
    Error = error;
    ResponseHeaders = new(headers);
    ResponseExcerpt = excerpt.Take(4096).ToArray();
  }

  internal void Abandon(DateTimeOffset now)
  {
    Finish(now, null, "lease_expired", [], []);
    Outcome = "Abandoned";
  }

  private Attempt() { }
}
