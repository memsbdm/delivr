using Delivr.Application.Abstractions.Outbound;
using Delivr.Application.Abstractions.Persistence;

namespace Delivr.Application.Features.Deliveries;

public sealed class ProcessDeliveryHandler(IDeliveryRepository deliveries, IOutboundDelivery outbound,
    IDestinationRepository destinations, TimeProvider clock)
{
  public async Task<bool> Handle(CancellationToken cancellationToken)
  {
    var delivery = await deliveries.StartNext(cancellationToken);
    if (delivery is null) return false;
    var secrets = await destinations.GetSigningSecrets(delivery.DestinationId, clock.GetUtcNow(), cancellationToken);
    var response = await outbound.Send(new(delivery.Id, delivery.EventId, delivery.Destination.Url.Value,
        delivery.Event.Body, delivery.Event.ContentType, secrets, delivery.Destination.SimulatorMode), cancellationToken);
    await deliveries.Complete(delivery, response, cancellationToken);
    return true;
  }
}
