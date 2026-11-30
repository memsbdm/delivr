using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using OneOf;

namespace Delivr.Application.Features.Destinations;

public sealed class GetDestinationHandler(ICurrentOrganization currentOrganization, IDestinationRepository destinations)
{
  public async Task<OneOf<Destination, DestinationNotFound, OrganizationAccessDenied>> Handle(
      Guid projectId, Guid destinationId, CancellationToken cancellationToken)
  {
    var organizationId = await currentOrganization.GetOrganizationId(cancellationToken);
    if (!organizationId.HasValue) return new OrganizationAccessDenied();
    return await destinations.GetById(organizationId.Value, projectId, destinationId, cancellationToken)
        ?? OneOf<Destination, DestinationNotFound, OrganizationAccessDenied>.FromT1(new DestinationNotFound());
  }
}
