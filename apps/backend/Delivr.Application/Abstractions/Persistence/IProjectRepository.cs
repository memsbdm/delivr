using Delivr.Domain.Entities;

namespace Delivr.Application.Abstractions.Persistence;

public interface IProjectRepository
{
  Task<IReadOnlyList<Project>> List(Guid organizationId, bool includeArchived, CancellationToken cancellationToken);
  Task<Project?> GetById(Guid organizationId, Guid projectId, CancellationToken cancellationToken);
  Task<bool> TryCreate(Project project, CancellationToken cancellationToken);
  Task<bool> TryUpdate(Project project, CancellationToken cancellationToken);
  Task Update(Project project, CancellationToken cancellationToken);
}
