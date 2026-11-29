using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;

namespace Delivr.Application.Abstractions.Persistence;

public interface ISourceRepository
{
  Task<IReadOnlyList<Source>> List(Guid organizationId, Guid projectId, bool includeArchived, CancellationToken cancellationToken);
  Task<Source?> GetById(Guid organizationId, Guid projectId, Guid sourceId, CancellationToken cancellationToken);
  Task<Source?> GetAcceptingByRoutingKey(RoutingKey routingKey, DateTimeOffset now, CancellationToken cancellationToken);
  Task<bool> ProjectIsActive(Guid organizationId, Guid projectId, CancellationToken cancellationToken);
  Task Add(Source source, CancellationToken cancellationToken);
  Task Update(Source source, CancellationToken cancellationToken);
}
