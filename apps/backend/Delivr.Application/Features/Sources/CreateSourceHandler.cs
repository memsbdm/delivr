using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using OneOf;

namespace Delivr.Application.Features.Sources;

public sealed class CreateSourceHandler(ICurrentOrganization currentOrganization, ISourceRepository sources)
{
  public async Task<OneOf<Source, InvalidSourceName, ProjectNotFound, OrganizationAccessDenied>> Handle(
      Guid projectId, string? name, CancellationToken cancellationToken)
  {
    var nameResult = SourceName.Create(name);
    if (!nameResult.TryPickT0(out var sourceName, out var invalidName)) return invalidName;
    var organizationId = await currentOrganization.GetOrganizationId(cancellationToken);
    if (!organizationId.HasValue) return new OrganizationAccessDenied();
    if (!await sources.ProjectIsActive(organizationId.Value, projectId, cancellationToken)) return new ProjectNotFound();
    var source = new Source(projectId, sourceName, RoutingKey.Generate());
    await sources.Add(source, cancellationToken);
    return source;
  }
}
