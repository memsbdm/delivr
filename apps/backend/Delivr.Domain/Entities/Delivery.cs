namespace Delivr.Domain.Entities;

public sealed class Delivery
{
  public Guid Id { get; private set; } = Guid.CreateVersion7();
  public Guid EventId { get; private set; }
  public Event Event { get; private set; } = null!;
  public Guid DestinationId { get; private set; }
  public Destination Destination { get; private set; } = null!;
  public string Status { get; private set; } = "Pending";
  public DateTimeOffset CreatedAt { get; private set; }

  public Delivery(Guid eventId, Guid destinationId, DateTimeOffset createdAt)
  {
    EventId = eventId;
    DestinationId = destinationId;
    CreatedAt = createdAt;
  }

  private Delivery() { }
}
