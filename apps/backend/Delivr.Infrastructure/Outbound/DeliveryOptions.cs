namespace Delivr.Infrastructure.Outbound;

public sealed class DeliveryOptions
{
  public bool Enabled { get; set; }
  public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);
  public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromMinutes(1);
  public int MaxConcurrency { get; set; } = 8;
  public int MaxConcurrencyPerDestination { get; set; } = 2;
}
