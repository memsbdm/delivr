using Delivr.Domain.ValueObjects;

namespace Delivr.Domain.Entities;

public sealed class Project : IHasTimestamps
{
  public Guid Id { get; set; }
  public DateTimeOffset CreatedAt { get; set; }
  public DateTimeOffset UpdatedAt { get; set; }
  public Guid OrganizationId { get; set; }
  public Organization Organization { get; set; } = null!;
  public ProjectName Name { get; private set; } = null!;
  public DateTimeOffset? ArchivedAt { get; private set; }
  public bool IsArchived => ArchivedAt.HasValue;

  public Project(Guid organizationId, ProjectName name)
  {
    Id = Guid.CreateVersion7();
    OrganizationId = organizationId;
    Name = name;
  }

  public void Rename(ProjectName name)
  {
    Name = name;
  }

  public void Archive(DateTimeOffset archivedAt)
  {
    ArchivedAt ??= archivedAt;
  }

  private Project() { }
}
