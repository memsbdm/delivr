namespace Delivr.Domain.Entities;

public sealed class DemoSession
{
  public Guid Id { get; set; } = Guid.NewGuid();
  public Guid OrganizationId { get; set; }
  public Organization Organization { get; set; } = null!;
  public DateTimeOffset ExpiresAt { get; set; }
}
