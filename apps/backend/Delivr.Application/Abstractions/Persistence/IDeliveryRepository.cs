using Delivr.Application.Abstractions.Outbound;
using Delivr.Domain.Entities;

namespace Delivr.Application.Abstractions.Persistence;

public interface IDeliveryRepository
{
  Task<Delivery?> Replay(Guid organizationId, Guid eventId, Guid deliveryId, CancellationToken cancellationToken);
  Task<Delivery?> StartNext(CancellationToken cancellationToken);
  Task<bool> Complete(Delivery delivery, DeliveryResponse response, CancellationToken cancellationToken);
}
