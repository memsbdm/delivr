using Delivr.Domain.ValueObjects;

namespace Delivr.Domain.Entities;

public class User : IHasTimestamps
{
  public Guid Id { get; set; }
  public DateTimeOffset CreatedAt { get; set; }
  public DateTimeOffset UpdatedAt { get; set; }
  public Guid OrganizationId { get; set; }
  public Organization Organization { get; set; } = null!;
  public FullName FullName { get; set; } = null!;
  public Email Email { get; set; } = null!;
  public string PasswordHash { get; set; } = null!;

  public User(Guid organizationId, FullName fullName, Email email, string passwordHash)
  {
    Id = Guid.CreateVersion7();
    OrganizationId = organizationId;
    FullName = fullName;
    Email = email;
    PasswordHash = passwordHash;
  }

  private User() { } // For EF Core
}
