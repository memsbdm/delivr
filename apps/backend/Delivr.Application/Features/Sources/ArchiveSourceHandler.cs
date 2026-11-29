using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using OneOf;

namespace Delivr.Application.Features.Sources;

public sealed class ArchiveSourceHandler(ICurrentOrganization currentOrganization, ISourceRepository sources, TimeProvider timeProvider)
{
  public async Task<OneOf<Source, SourceNotFound, OrganizationAccessDenied>> Handle(
      Guid projectId, Guid sourceId, CancellationToken cancellationToken)
  {
    var organizationId = await currentOrganization.GetOrganizationId(cancellationToken);
    if (!organizationId.HasValue) return new OrganizationAccessDenied();
    var source = await sources.GetById(organizationId.Value, projectId, sourceId, cancellationToken);
    if (source is null) return new SourceNotFound();
    if (!source.IsArchived)
    {
      source.Archive(timeProvider.GetUtcNow());
      await sources.Update(source, cancellationToken);
    }
    return source;
  }
}
