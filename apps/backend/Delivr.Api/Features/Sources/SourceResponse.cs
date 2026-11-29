using Delivr.Domain.Entities;

namespace Delivr.Api.Features.Sources;

public sealed record SourceResponse(
    Guid Id,
    Guid ProjectId,
    string Name,
    string RoutingUrl,
    string? PreviousRoutingUrl,
    DateTimeOffset? PreviousRoutingKeyExpiresAt,
    bool IsEnabled,
    bool IsArchived,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
  public static SourceResponse From(Source source, HttpRequest request)
  {
    var ingressBase = $"{request.Scheme}://{request.Host}{request.PathBase}/ingress/";
    return new(
        source.Id,
        source.ProjectId,
        source.Name.Value,
        ingressBase + source.RoutingKey.Value,
        source.PreviousRoutingKey is null ? null : ingressBase + source.PreviousRoutingKey.Value,
        source.PreviousRoutingKeyExpiresAt,
        source.IsEnabled,
        source.IsArchived,
        source.CreatedAt,
        source.UpdatedAt);
  }
}
