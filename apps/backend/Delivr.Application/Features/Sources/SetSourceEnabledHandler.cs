using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using OneOf;

namespace Delivr.Application.Features.Sources;

public sealed class SetSourceEnabledHandler(ICurrentOrganization currentOrganization, ISourceRepository sources)
{
  public async Task<OneOf<Source, SourceNotFound, SourceArchived, OrganizationAccessDenied>> Handle(
      Guid projectId, Guid sourceId, bool enabled, CancellationToken cancellationToken)
  {
    var organizationId = await currentOrganization.GetOrganizationId(cancellationToken);
    if (!organizationId.HasValue) return new OrganizationAccessDenied();
    var source = await sources.GetById(organizationId.Value, projectId, sourceId, cancellationToken);
    if (source is null) return new SourceNotFound();
    if (source.IsArchived) return new SourceArchived();
    source.SetEnabled(enabled);
    await sources.Update(source, cancellationToken);
    return source;
  }
}
