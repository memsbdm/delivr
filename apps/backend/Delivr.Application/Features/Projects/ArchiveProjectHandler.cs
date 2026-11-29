using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using OneOf;

namespace Delivr.Application.Features.Projects;

public sealed class ArchiveProjectHandler(
    ICurrentOrganization currentOrganization,
    IProjectRepository projectRepository,
    TimeProvider timeProvider)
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

    var project = await projectRepository.GetById(organizationId.Value, projectId, cancellationToken);
    if (project is null)
    {
      return new ProjectNotFound();
    }

    if (!project.IsArchived)
    {
      project.Archive(timeProvider.GetUtcNow());
      await projectRepository.Update(project, cancellationToken);
    }

    return project;
  }
}
