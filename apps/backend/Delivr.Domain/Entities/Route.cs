namespace Delivr.Domain.Entities;

public sealed class Route : IHasTimestamps
{
  public Guid Id { get; set; }
  public DateTimeOffset CreatedAt { get; set; }
  public DateTimeOffset UpdatedAt { get; set; }
  public Guid ProjectId { get; set; }
  public Project Project { get; set; } = null!;
  public Guid SourceId { get; set; }
  public Source Source { get; set; } = null!;
  public Guid DestinationId { get; set; }
  public Destination Destination { get; set; } = null!;

  public Route(Guid projectId, Guid sourceId, Guid destinationId)
  {
    Id = Guid.CreateVersion7();
    ProjectId = projectId;
    SourceId = sourceId;
    DestinationId = destinationId;
  }

  private Route() { }
}
