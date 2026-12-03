namespace Delivr.Infrastructure.Outbound;

public sealed class DeliveryOptions
{
  public bool Enabled { get; set; }
  public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);
}
