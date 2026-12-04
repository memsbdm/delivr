using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Delivr.Infrastructure.Observability;

// Only these application-owned instruments are exported. No raw HTTP or SQL diagnostics.
public static class OperationalTelemetry
{
  public const string Name = "Delivr";
  private static readonly ActivitySource Source = new(Name);
  private static readonly Meter Meter = new(Name);
  public static readonly Histogram<double> HttpDuration = Meter.CreateHistogram<double>("delivr.http.duration", "s");
  public static readonly Histogram<double> AttemptDuration = Meter.CreateHistogram<double>("delivr.attempt.duration", "ms");
  public static readonly Counter<long> DeliveryOutcomes = Meter.CreateCounter<long>("delivr.delivery.outcomes");
  public static readonly Counter<long> LeaseRecoveries = Meter.CreateCounter<long>("delivr.lease.recoveries");
  public static readonly Counter<long> RetentionDeletedRoots = Meter.CreateCounter<long>("delivr.retention.deleted");
  public static readonly Gauge<long> QueueDepth = Meter.CreateGauge<long>("delivr.queue.depth");

  public static Activity? Start(string operation)
  {
    var parent = Activity.Current?.Context ?? default;
    // Preserve correlation IDs, not caller-controlled tracestate or inherited baggage.
    var activity = Source.StartActivity(operation, ActivityKind.Internal,
        new ActivityContext(parent.TraceId, parent.SpanId, parent.TraceFlags));
    if (activity is not null)
    {
      activity.TraceStateString = null;
      foreach (var item in activity.Baggage.ToArray()) activity.SetBaggage(item.Key, null);
    }
    return activity;
  }
}
