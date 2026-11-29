using Delivr.Domain.ValueObjects;

namespace Delivr.Domain.Entities;

public sealed class Source : IHasTimestamps
{
  public Guid Id { get; set; }
  public DateTimeOffset CreatedAt { get; set; }
  public DateTimeOffset UpdatedAt { get; set; }
  public Guid ProjectId { get; set; }
  public Project Project { get; set; } = null!;
  public SourceName Name { get; private set; } = null!;
  public RoutingKey RoutingKey { get; private set; } = null!;
  public RoutingKey? PreviousRoutingKey { get; private set; }
  public DateTimeOffset? PreviousRoutingKeyExpiresAt { get; private set; }
  public bool IsEnabled { get; private set; } = true;
  public DateTimeOffset? ArchivedAt { get; private set; }
  public bool IsArchived => ArchivedAt.HasValue;

  public Source(Guid projectId, SourceName name, RoutingKey routingKey)
  {
    Id = Guid.CreateVersion7();
    ProjectId = projectId;
    Name = name;
    RoutingKey = routingKey;
  }

  public void SetEnabled(bool enabled)
  {
    if (!IsArchived)
    {
      IsEnabled = enabled;
    }
  }

  public void Archive(DateTimeOffset archivedAt)
  {
    ArchivedAt ??= archivedAt;
    IsEnabled = false;
  }

  public void Rotate(RoutingKey routingKey, DateTimeOffset? previousKeyExpiresAt)
  {
    PreviousRoutingKey = previousKeyExpiresAt.HasValue ? RoutingKey : null;
    PreviousRoutingKeyExpiresAt = previousKeyExpiresAt;
    RoutingKey = routingKey;
  }

  public bool Accepts(RoutingKey key, DateTimeOffset now) =>
      IsEnabled && !IsArchived
      && (RoutingKey == key
          || (PreviousRoutingKey == key && PreviousRoutingKeyExpiresAt > now));

  private Source() { }
}
