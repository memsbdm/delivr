using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using OneOf;

namespace Delivr.Application.Features.Projects;

public sealed class RenameProjectHandler(
    ICurrentOrganization currentOrganization,
    IProjectRepository projectRepository)
{
  public async Task<OneOf<Project, InvalidProjectName, ProjectNotFound, ProjectNameAlreadyTaken, ProjectAlreadyArchived, OrganizationAccessDenied>> Handle(
      Guid projectId,
      string? name,
      CancellationToken cancellationToken)
  {
    var nameResult = ProjectName.Create(name);
    if (!nameResult.TryPickT0(out var projectName, out var invalidName))
    {
      return invalidName;
    }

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

    if (project.IsArchived)
    {
      return new ProjectAlreadyArchived();
    }

    project.Rename(projectName);
    return await projectRepository.TryUpdate(project, cancellationToken)
        ? project
        : new ProjectNameAlreadyTaken();
  }
}
