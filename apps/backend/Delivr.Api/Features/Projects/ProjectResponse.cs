using Delivr.Domain.Entities;

namespace Delivr.Api.Features.Projects;

public sealed record ProjectResponse(
    Guid Id,
    string Name,
    bool IsArchived,
    DateTimeOffset? ArchivedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
  public static ProjectResponse From(Project project) => new(
      project.Id,
      project.Name.Value,
      project.IsArchived,
      project.ArchivedAt,
      project.CreatedAt,
      project.UpdatedAt);
}
