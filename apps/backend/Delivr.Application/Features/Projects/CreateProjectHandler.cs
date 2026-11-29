using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using OneOf;

namespace Delivr.Application.Features.Projects;

public sealed class CreateProjectHandler(
    ICurrentOrganization currentOrganization,
    IProjectRepository projectRepository)
{
  public async Task<OneOf<Project, InvalidProjectName, ProjectNameAlreadyTaken, OrganizationAccessDenied>> Handle(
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

    var project = new Project(organizationId.Value, projectName);
    return await projectRepository.TryCreate(project, cancellationToken)
        ? project
        : new ProjectNameAlreadyTaken();
  }
}
