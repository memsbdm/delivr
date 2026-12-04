using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using OneOf;

namespace Delivr.Application.Features.Destinations;

public sealed record ArchiveDestinationCommand(Guid ProjectId, Guid DestinationId);

public sealed class ArchiveDestinationHandler(
    ICurrentOrganization currentOrganization,
    IDestinationRepository destinations,
    TimeProvider timeProvider)
{
  public async Task<OneOf<Destination, DestinationNotFound, OrganizationAccessDenied>> Handle(
      ArchiveDestinationCommand command,
      CancellationToken cancellationToken)
  {
    var organizationId = await currentOrganization.GetOrganizationId(cancellationToken);
    if (!organizationId.HasValue) return new OrganizationAccessDenied();
    var destination = await destinations.Archive(
        organizationId.Value,
        command.ProjectId,
        command.DestinationId,
        timeProvider.GetUtcNow(),
        cancellationToken);
    if (destination is null) return new DestinationNotFound();
    return destination;
  }
}
