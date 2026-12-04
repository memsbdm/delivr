using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Application.Features.Events;
using Delivr.Domain.Entities;
using OneOf;

namespace Delivr.Application.Features.Deliveries;

public sealed record DeliveryNotFound;

public sealed class ReplayDeliveryHandler(ICurrentOrganization currentOrganization, IDeliveryRepository deliveries)
{
  public async Task<OneOf<Delivery, DeliveryNotFound, OrganizationAccessDenied>> Handle(
      Guid eventId, Guid deliveryId, CancellationToken cancellationToken)
  {
    var organizationId = await currentOrganization.GetOrganizationId(cancellationToken);
    if (!organizationId.HasValue) return new OrganizationAccessDenied();
    var replay = await deliveries.Replay(organizationId.Value, eventId, deliveryId, cancellationToken);
    return replay is null ? new DeliveryNotFound() : replay;
  }
}
