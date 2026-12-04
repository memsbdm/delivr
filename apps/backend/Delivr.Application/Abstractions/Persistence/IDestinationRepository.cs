using Delivr.Application.Abstractions.Security;
using Delivr.Domain.Entities;

namespace Delivr.Application.Abstractions.Persistence;

public interface IDestinationRepository
{
  Task<IReadOnlyList<Destination>> List(Guid organizationId, Guid projectId, bool includeArchived, CancellationToken cancellationToken);
  Task<Destination?> GetById(Guid organizationId, Guid projectId, Guid destinationId, CancellationToken cancellationToken);
  Task<bool> ProjectIsActive(Guid organizationId, Guid projectId, CancellationToken cancellationToken);
  Task Add(Destination destination, CancellationToken cancellationToken);
  Task Update(Destination destination, CancellationToken cancellationToken);
  Task<Destination?> SetEnabled(Guid organizationId, Guid projectId, Guid destinationId,
      bool enabled, CancellationToken cancellationToken);
  Task<Destination?> Archive(Guid organizationId, Guid projectId, Guid destinationId,
      DateTimeOffset archivedAt, CancellationToken cancellationToken);
  Task<IReadOnlyList<ProtectedSecret>> GetSigningSecrets(Guid destinationId, DateTimeOffset now, CancellationToken cancellationToken);
  Task<Destination?> RotateSigningSecret(Guid organizationId, Guid projectId, Guid destinationId,
      ProtectedSecret secret, DateTimeOffset? previousSecretExpiresAt, CancellationToken cancellationToken);
}
