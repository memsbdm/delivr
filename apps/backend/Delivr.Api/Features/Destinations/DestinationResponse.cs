using Delivr.Domain.Entities;

namespace Delivr.Api.Features.Destinations;

public sealed record DestinationResponse(
    Guid Id,
    Guid ProjectId,
    string Name,
    string Url,
    bool IsEnabled,
    bool IsArchived,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
  public static DestinationResponse From(Destination destination) =>
      new(
          destination.Id,
          destination.ProjectId,
          destination.Name.Value,
          destination.Url.Value,
          destination.IsEnabled,
          destination.IsArchived,
          destination.CreatedAt,
          destination.UpdatedAt);
}
