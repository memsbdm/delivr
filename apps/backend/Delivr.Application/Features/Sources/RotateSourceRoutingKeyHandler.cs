using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using OneOf;

namespace Delivr.Application.Features.Sources;

public sealed class RotateSourceRoutingKeyHandler(ICurrentOrganization currentOrganization, ISourceRepository sources, TimeProvider timeProvider)
{
  public const int MinimumOverlapHours = 1;
  public const int MaximumOverlapHours = 168;

  public async Task<OneOf<Source, SourceNotFound, SourceArchived, InvalidOverlapHours, OrganizationAccessDenied>> Handle(
      Guid projectId, Guid sourceId, int? overlapHours, CancellationToken cancellationToken)
  {
    if (overlapHours is < MinimumOverlapHours or > MaximumOverlapHours)
      return new InvalidOverlapHours($"Overlap must be between {MinimumOverlapHours} and {MaximumOverlapHours} hours.");
    var organizationId = await currentOrganization.GetOrganizationId(cancellationToken);
    if (!organizationId.HasValue) return new OrganizationAccessDenied();
    var source = await sources.GetById(organizationId.Value, projectId, sourceId, cancellationToken);
    if (source is null) return new SourceNotFound();
    if (source.IsArchived) return new SourceArchived();
    var expiresAt = overlapHours.HasValue ? timeProvider.GetUtcNow().AddHours(overlapHours.Value) : (DateTimeOffset?)null;
    source.Rotate(RoutingKey.Generate(), expiresAt);
    await sources.Update(source, cancellationToken);
    return source;
  }
}
