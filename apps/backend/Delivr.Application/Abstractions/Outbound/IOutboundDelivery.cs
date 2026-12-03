namespace Delivr.Application.Abstractions.Outbound;

public sealed record OutboundMessage(Guid DeliveryId, Guid EventId, string Url, byte[] Body, string ContentType);
public sealed record DeliveryResponse(int? StatusCode, string? Error, Dictionary<string, string> Headers,
    byte[] Excerpt, string? RetryAfter);

public interface IOutboundDelivery
{
  Task<DeliveryResponse> Send(OutboundMessage message, CancellationToken cancellationToken);
}
