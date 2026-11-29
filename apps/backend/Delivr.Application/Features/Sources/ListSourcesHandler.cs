using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using OneOf;

namespace Delivr.Application.Features.Sources;

public sealed class ListSourcesHandler(ICurrentOrganization currentOrganization, ISourceRepository sources)
{
  public async Task<OneOf<IReadOnlyList<Source>, ProjectNotFound, OrganizationAccessDenied>> Handle(
      Guid projectId, bool includeArchived, CancellationToken cancellationToken)
  {
    var organizationId = await currentOrganization.GetOrganizationId(cancellationToken);
    if (!organizationId.HasValue) return new OrganizationAccessDenied();
    if (!await sources.ProjectIsActive(organizationId.Value, projectId, cancellationToken)) return new ProjectNotFound();
    return OneOf<IReadOnlyList<Source>, ProjectNotFound, OrganizationAccessDenied>.FromT0(
        await sources.List(organizationId.Value, projectId, includeArchived, cancellationToken));
  }
}
