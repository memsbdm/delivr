using System.Globalization;
using System.Numerics;

namespace Delivr.Domain.Entities;

public sealed class Delivery
{
  public Guid Id { get; private set; } = Guid.CreateVersion7();
  public Guid EventId { get; private set; }
  public Event Event { get; private set; } = null!;
  public Guid DestinationId { get; private set; }
  public Destination Destination { get; private set; } = null!;
  public Guid? ReplayedFromDeliveryId { get; private set; }
  public string Status { get; private set; } = "Pending";
  public DateTimeOffset CreatedAt { get; private set; }
  public DateTimeOffset? NextAttemptAt { get; private set; }
  public Guid? LeaseToken { get; private set; }
  public DateTimeOffset? LeaseExpiresAt { get; private set; }
  public List<Attempt> Attempts { get; private set; } = [];

  private static readonly int[] Delays = [5, 30, 120, 600, 3600, 14400, 43200];

  public Delivery(Guid eventId, Guid destinationId, DateTimeOffset createdAt)
  {
    EventId = eventId;
    DestinationId = destinationId;
    CreatedAt = createdAt;
    NextAttemptAt = createdAt;
  }

  public Delivery Replay(DateTimeOffset createdAt) =>
      new(EventId, DestinationId, createdAt) { ReplayedFromDeliveryId = Id };

  public void Pause()
  {
    if (Status is "Pending" or "Retrying") Status = "Paused";
  }

  public void Resume()
  {
    if (Status == "Paused") Status = Attempts.Count == 0 ? "Pending" : "Retrying";
  }

  public Attempt Start(TimeProvider clock, TimeSpan leaseDuration)
  {
    var now = clock.GetUtcNow();
    if (Status is not ("Pending" or "Retrying") || NextAttemptAt > now || Attempts.Count >= 8)
      throw new InvalidOperationException("Delivery is not due.");
    if (leaseDuration <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(leaseDuration));
    var attempt = new Attempt(Id, Attempts.Count + 1, now);
    Attempts.Add(attempt);
    Status = "Processing";
    NextAttemptAt = null;
    LeaseToken = Guid.NewGuid();
    LeaseExpiresAt = now.Add(leaseDuration);
    return attempt;
  }

  public void Complete(TimeProvider clock, int? statusCode, string? error,
      Dictionary<string, string> headers, byte[] excerpt, string? retryAfter, double jitter)
  {
    if (Status != "Processing") throw new InvalidOperationException("Delivery is not processing.");
    var now = clock.GetUtcNow();
    Attempts[^1].Finish(now, statusCode, error, headers, excerpt);
    // A received HTTP status is authoritative; an incomplete diagnostic body must not resend a 2xx or 4xx.
    var retryable = statusCode is null or 408 or 429 or >= 500 and <= 599;
    Status = retryable ? Attempts.Count < 8 ? "Retrying" : "Failed"
        : statusCode is >= 200 and <= 299 ? "Delivered" : "Failed";
    NextAttemptAt = Status == "Retrying"
        ? now.Add(RetryDelay(now, retryAfter, jitter)) : null;
    LeaseToken = null;
    LeaseExpiresAt = null;
  }

  public void Abandon(TimeProvider clock, double jitter)
  {
    var now = clock.GetUtcNow();
    if (Status != "Processing" || LeaseExpiresAt > now)
      throw new InvalidOperationException("Delivery lease has not expired.");
    Attempts.Single(value => value.FinishedAt == null).Abandon(now);
    Status = Attempts.Count < 8 ? "Retrying" : "Failed";
    NextAttemptAt = Status == "Retrying" ? now.Add(RetryDelay(now, null, jitter)) : null;
    LeaseToken = null;
    LeaseExpiresAt = null;
  }

  private TimeSpan RetryDelay(DateTimeOffset now, string? retryAfter, double jitter)
  {
    if (retryAfter is not null)
    {
      if (BigInteger.TryParse(retryAfter, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
        return TimeSpan.FromSeconds((double)BigInteger.Clamp(seconds, 1, 86400));
      if (DateTimeOffset.TryParseExact(retryAfter, "r", CultureInfo.InvariantCulture,
          DateTimeStyles.AssumeUniversal, out var date))
        return TimeSpan.FromSeconds(Math.Clamp((date - now).TotalSeconds, 1, 86400));
    }
    return TimeSpan.FromSeconds(Delays[Attempts.Count - 1] * (0.8 + Math.Clamp(jitter, 0, 1) * 0.4));
  }

  private Delivery() { }
}
