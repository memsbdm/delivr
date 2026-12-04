using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using OneOf;

namespace Delivr.Application.Features.Destinations;

public sealed record SetDestinationEnabledCommand(Guid ProjectId, Guid DestinationId, bool Enabled);

public sealed class SetDestinationEnabledHandler(ICurrentOrganization currentOrganization, IDestinationRepository destinations)
{
  public async Task<OneOf<Destination, DestinationNotFound, DestinationArchived, OrganizationAccessDenied>> Handle(
      SetDestinationEnabledCommand command, CancellationToken cancellationToken)
  {
    var organizationId = await currentOrganization.GetOrganizationId(cancellationToken);
    if (!organizationId.HasValue) return new OrganizationAccessDenied();
    var destination = await destinations.SetEnabled(
        organizationId.Value, command.ProjectId, command.DestinationId, command.Enabled, cancellationToken);
    if (destination is null) return new DestinationNotFound();
    if (destination.IsArchived) return new DestinationArchived();
    return destination;
  }
}
