using System.Text.Json.Serialization;
using Delivr.Domain.Entities;

namespace Delivr.Api.Features.Destinations;

public record DestinationResponse(
    [property: JsonRequired] Guid Id,
    [property: JsonRequired] Guid ProjectId,
    [property: JsonRequired] string Name,
    [property: JsonRequired] string Url,
    [property: JsonRequired] bool IsEnabled,
    [property: JsonRequired] bool IsArchived,
    [property: JsonRequired] DateTimeOffset CreatedAt,
    [property: JsonRequired] DateTimeOffset UpdatedAt)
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
