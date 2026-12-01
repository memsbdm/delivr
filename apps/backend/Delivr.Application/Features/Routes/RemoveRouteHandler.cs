using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using OneOf;

namespace Delivr.Application.Features.Routes;

public sealed class RemoveRouteHandler(ICurrentOrganization currentOrganization, IRouteRepository routes)
{
  public async Task<OneOf<RemovedRoute, RouteNotFound, OrganizationAccessDenied>> Handle(
      Guid projectId, Guid routeId, CancellationToken cancellationToken)
  {
    var organizationId = await currentOrganization.GetOrganizationId(cancellationToken);
    if (!organizationId.HasValue) return new OrganizationAccessDenied();
    return await routes.Remove(organizationId.Value, projectId, routeId, cancellationToken)
        ? new RemovedRoute()
        : new RouteNotFound();
  }
}

public sealed record RemovedRoute;
