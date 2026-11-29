namespace Delivr.Domain.Entities;

public sealed class Organization : IHasTimestamps
{
  public Guid Id { get; set; }
  public DateTimeOffset CreatedAt { get; set; }
  public DateTimeOffset UpdatedAt { get; set; }

  public Organization()
  {
    Id = Guid.CreateVersion7();
  }
}
