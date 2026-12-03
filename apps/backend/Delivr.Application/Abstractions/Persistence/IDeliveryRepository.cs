using Delivr.Application.Abstractions.Outbound;
using Delivr.Domain.Entities;

namespace Delivr.Application.Abstractions.Persistence;

public interface IDeliveryRepository
{
  Task<Delivery?> StartNext(CancellationToken cancellationToken);
  Task<bool> Complete(Delivery delivery, DeliveryResponse response, CancellationToken cancellationToken);
}
