using Delivr.Domain.Entities;

namespace Delivr.UnitTests.Domain;

public sealed class DeliveryTests
{
  [Fact]
  public void ExpiredLeaseAbandonsTheAttemptAndConsumesTheRetryBudget()
  {
    var clock = new Clock();
    var delivery = new Delivery(Guid.NewGuid(), Guid.NewGuid(), clock.Now);
    double[] delays = [5, 30, 120, 600, 3600, 14400, 43200];
    for (var index = 0; index < 8; index++)
    {
      var attempt = delivery.Start(clock, TimeSpan.FromMinutes(1));
      Assert.NotNull(delivery.LeaseToken);
      Assert.Equal(clock.Now.AddMinutes(1), delivery.LeaseExpiresAt);
      Assert.Throws<InvalidOperationException>(() => delivery.Abandon(clock, 0.5));
      clock.Now = clock.Now.AddMinutes(1);
      delivery.Abandon(clock, 0.5);
      Assert.Equal("Abandoned", attempt.Outcome);
      Assert.Equal("lease_expired", attempt.Error);
      Assert.Equal(60000, attempt.DurationMs);
      Assert.Null(delivery.LeaseToken);
      Assert.Null(delivery.LeaseExpiresAt);
      if (index == 7) break;
      Assert.Equal(clock.Now.AddSeconds(delays[index]), delivery.NextAttemptAt);
      Assert.Throws<InvalidOperationException>(() => delivery.Start(clock, TimeSpan.FromMinutes(1)));
      clock.Now = delivery.NextAttemptAt!.Value;
    }
    Assert.Equal("Failed", delivery.Status);
    Assert.Null(delivery.NextAttemptAt);
    Assert.Equal(8, delivery.Attempts.Count);
  }

  [Theory]
  [InlineData(200, "Delivered")]
  [InlineData(299, "Delivered")]
  [InlineData(302, "Failed")]
  [InlineData(400, "Failed")]
  [InlineData(401, "Failed")]
  [InlineData(408, "Retrying")]
  [InlineData(429, "Retrying")]
  [InlineData(500, "Retrying")]
  [InlineData(599, "Retrying")]
  [InlineData(null, "Retrying")]
  public void CompletedAttemptClassifiesTheOutcome(int? code, string expected)
  {
    var clock = new Clock();
    var delivery = new Delivery(Guid.NewGuid(), Guid.NewGuid(), clock.GetUtcNow());
    var attempt = delivery.Start(clock, TimeSpan.FromMinutes(1));
    Assert.Equal("Processing", delivery.Status);
    Assert.Equal("Started", attempt.Outcome);
    clock.Now = clock.Now.AddMilliseconds(125);
    delivery.Complete(clock, code, code is null ? "network" : null, [], [], null, 0.5);
    Assert.Equal(expected, delivery.Status);
    Assert.Equal(125, attempt.DurationMs);
    Assert.Equal(code, attempt.StatusCode);
    Assert.Equal(clock.Now, attempt.FinishedAt);
    Assert.Throws<InvalidOperationException>(() => delivery.Complete(clock, code, null, [], [], null, 0.5));
  }

  [Theory]
  [InlineData(200, "response_timeout", "Delivered")]
  [InlineData(400, "response_timeout", "Failed")]
  [InlineData(200, "response_network", "Delivered")]
  [InlineData(400, "response_network", "Failed")]
  public void DiagnosticCaptureFailureDoesNotOverrideTheReceivedStatus(int code, string error, string expected)
  {
    var clock = new Clock();
    var delivery = new Delivery(Guid.NewGuid(), Guid.NewGuid(), clock.Now);
    delivery.Start(clock, TimeSpan.FromMinutes(1));
    delivery.Complete(clock, code, error, [], [65], null, 0.5);
    Assert.Equal(expected, delivery.Status);
    Assert.Null(delivery.NextAttemptAt);
    Assert.Equal(error, Assert.Single(delivery.Attempts).Error);
  }

  [Fact]
  public void CompletedDiagnosticsCannotBeChangedThroughInputsOrReturnedCollections()
  {
    var clock = new Clock();
    var delivery = new Delivery(Guid.NewGuid(), Guid.NewGuid(), clock.Now);
    var attempt = delivery.Start(clock, TimeSpan.FromMinutes(1));
    Dictionary<string, string> headers = new() { ["content-type"] = "text/plain" };
    byte[] excerpt = [65, 66];
    delivery.Complete(clock, 200, null, headers, excerpt, null, 0.5);
    headers.Clear();
    excerpt[0] = 0;
    attempt.ResponseHeaders.Clear();
    attempt.ResponseExcerpt[1] = 0;
    Assert.Equal("text/plain", attempt.ResponseHeaders["content-type"]);
    Assert.Equal(new byte[] { 65, 66 }, attempt.ResponseExcerpt);
  }

  [Fact]
  public void EightAttemptsUseTheGlobalScheduleAndReplayGetsAnIndependentBudget()
  {
    var clock = new Clock();
    var delivery = new Delivery(Guid.NewGuid(), Guid.NewGuid(), clock.Now);
    double[] delays = [5, 30, 120, 600, 3600, 14400, 43200];
    for (var index = 0; index < 8; index++)
    {
      delivery.Start(clock, TimeSpan.FromMinutes(1));
      delivery.Complete(clock, 503, null, [], [], null, 0.5);
      if (index == 7) break;
      Assert.Equal(clock.Now.AddSeconds(delays[index]), delivery.NextAttemptAt);
      Assert.Throws<InvalidOperationException>(() => delivery.Start(clock, TimeSpan.FromMinutes(1)));
      clock.Now = delivery.NextAttemptAt!.Value;
    }
    Assert.Equal("Failed", delivery.Status);
    Assert.Null(delivery.NextAttemptAt);
    Assert.Equal(8, delivery.Attempts.Count);
    Assert.Throws<InvalidOperationException>(() => delivery.Start(clock, TimeSpan.FromMinutes(1)));

    clock.Now = clock.Now.AddHours(2);
    var replay = delivery.Replay(clock.Now);
    Assert.NotEqual(delivery.Id, replay.Id);
    Assert.Equal(delivery.Id, replay.ReplayedFromDeliveryId);
    Assert.Equal(delivery.EventId, replay.EventId);
    Assert.Equal(delivery.DestinationId, replay.DestinationId);
    Assert.Equal(clock.Now, replay.CreatedAt);
    Assert.Equal(clock.Now, replay.NextAttemptAt);
    Assert.Equal("Pending", replay.Status);
    Assert.Empty(replay.Attempts);
    Assert.Null(replay.LeaseToken);
    Assert.Null(replay.LeaseExpiresAt);
    for (var index = 0; index < 8; index++)
    {
      replay.Start(clock, TimeSpan.FromMinutes(1));
      replay.Complete(clock, 503, null, [], [], null, 0.5);
      if (replay.NextAttemptAt.HasValue) clock.Now = replay.NextAttemptAt.Value;
    }
    Assert.Equal("Failed", replay.Status);
    Assert.Equal(8, replay.Attempts.Count);
    Assert.Equal("Failed", delivery.Status);
    Assert.Equal(8, delivery.Attempts.Count);
    Assert.Null(delivery.ReplayedFromDeliveryId);
  }

  [Theory]
  [InlineData(0, null, 4)]
  [InlineData(1, null, 6)]
  [InlineData(0.5, "0", 1)]
  [InlineData(0.5, "17", 17)]
  [InlineData(0.5, "999999999999999999999", 86400)]
  [InlineData(0.5, "invalid", 5)]
  [InlineData(0.5, "-5", 5)]
  [InlineData(0.5, "Tue, 01 Dec 2026 12:03:00 GMT", 180)]
  [InlineData(0.5, "Tue, 01 Dec 2026 11:00:00 GMT", 1)]
  public void RetryDelayIsJitteredAndRetryAfterIsBounded(double jitter, string? retryAfter, int seconds)
  {
    var clock = new Clock();
    var delivery = new Delivery(Guid.NewGuid(), Guid.NewGuid(), clock.Now);
    delivery.Start(clock, TimeSpan.FromMinutes(1));
    delivery.Complete(clock, 429, null, [], [], retryAfter, jitter);
    Assert.Equal(clock.Now.AddSeconds(seconds), delivery.NextAttemptAt);
  }

  private sealed class Clock : TimeProvider
  {
    public DateTimeOffset Now { get; set; } = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
  }
}
