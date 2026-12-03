using Delivr.Application.Abstractions.Outbound;
using Delivr.Application.Abstractions.Persistence;

namespace Delivr.Application.Features.Deliveries;

public sealed class ProcessDeliveryHandler(IDeliveryRepository deliveries, IOutboundDelivery outbound, TimeProvider clock)
{
  public async Task<bool> Handle(CancellationToken cancellationToken)
  {
    var delivery = await deliveries.StartNext(cancellationToken);
    if (delivery is null) return false;
    var response = await outbound.Send(new(delivery.Id, delivery.EventId, delivery.Destination.Url.Value,
        delivery.Event.Body, delivery.Event.ContentType), cancellationToken);
    delivery.Complete(clock, response.StatusCode, response.Error, response.Headers, response.Excerpt,
        response.RetryAfter, Random.Shared.NextDouble());
    await deliveries.Save(cancellationToken);
    return true;
  }
}
