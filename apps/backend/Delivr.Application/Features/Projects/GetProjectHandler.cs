using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using OneOf;

namespace Delivr.Application.Features.Projects;

public sealed class GetProjectHandler(
    ICurrentOrganization currentOrganization,
    IProjectRepository projectRepository)
{
  public async Task<OneOf<Project, ProjectNotFound, OrganizationAccessDenied>> Handle(
      Guid projectId,
      CancellationToken cancellationToken)
  {
    var organizationId = await currentOrganization.GetOrganizationId(cancellationToken);
    if (!organizationId.HasValue)
    {
      return new OrganizationAccessDenied();
    }

    return await projectRepository.GetById(organizationId.Value, projectId, cancellationToken)
        ?? OneOf<Project, ProjectNotFound, OrganizationAccessDenied>.FromT1(new ProjectNotFound());
  }
}
