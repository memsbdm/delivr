using Delivr.Domain.Entities;

namespace Delivr.Application.Abstractions.Persistence;

public enum AddRouteResult { Added, Duplicate }

public interface IRouteRepository
{
  Task<IReadOnlyList<Route>> List(Guid organizationId, Guid projectId, CancellationToken cancellationToken);
  Task<bool> ProjectIsActive(Guid organizationId, Guid projectId, CancellationToken cancellationToken);
  Task<bool> SourceIsActive(Guid organizationId, Guid projectId, Guid sourceId, CancellationToken cancellationToken);
  Task<bool> DestinationIsActive(Guid organizationId, Guid projectId, Guid destinationId, CancellationToken cancellationToken);
  Task<AddRouteResult> Add(Route route, CancellationToken cancellationToken);
  Task<bool> Remove(Guid organizationId, Guid projectId, Guid routeId, CancellationToken cancellationToken);
}
