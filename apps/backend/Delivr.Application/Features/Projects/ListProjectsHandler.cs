using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using OneOf;

namespace Delivr.Application.Features.Projects;

public sealed class ListProjectsHandler(
    ICurrentOrganization currentOrganization,
    IProjectRepository projectRepository)
{
  public async Task<OneOf<IReadOnlyList<Project>, OrganizationAccessDenied>> Handle(
      bool includeArchived,
      CancellationToken cancellationToken)
  {
    var organizationId = await currentOrganization.GetOrganizationId(cancellationToken);
    return organizationId.HasValue
        ? OneOf<IReadOnlyList<Project>, OrganizationAccessDenied>.FromT0(
            await projectRepository.List(organizationId.Value, includeArchived, cancellationToken))
        : new OrganizationAccessDenied();
  }
}
