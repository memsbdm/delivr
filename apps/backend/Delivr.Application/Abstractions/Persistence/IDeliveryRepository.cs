using Delivr.Domain.Entities;

namespace Delivr.Application.Abstractions.Persistence;

public interface IDeliveryRepository
{
  Task<Delivery?> StartNext(CancellationToken cancellationToken);
  Task Save(CancellationToken cancellationToken);
}
