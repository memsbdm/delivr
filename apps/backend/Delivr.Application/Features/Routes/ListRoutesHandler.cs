using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using OneOf;

namespace Delivr.Application.Features.Routes;

public sealed class ListRoutesHandler(ICurrentOrganization currentOrganization, IRouteRepository routes)
{
  public async Task<OneOf<IReadOnlyList<Route>, ProjectNotFound, OrganizationAccessDenied>> Handle(Guid projectId, CancellationToken cancellationToken)
  {
    var organizationId = await currentOrganization.GetOrganizationId(cancellationToken);
    if (!organizationId.HasValue) return new OrganizationAccessDenied();
    if (!await routes.ProjectIsActive(organizationId.Value, projectId, cancellationToken)) return new ProjectNotFound();
    return OneOf<IReadOnlyList<Route>, ProjectNotFound, OrganizationAccessDenied>.FromT0(
        await routes.List(organizationId.Value, projectId, cancellationToken));
  }
}
