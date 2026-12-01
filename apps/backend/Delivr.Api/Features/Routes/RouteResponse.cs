using DomainRoute = Delivr.Domain.Entities.Route;

namespace Delivr.Api.Features.Routes;

public sealed record RouteResponse(Guid Id, Guid ProjectId, Guid SourceId, Guid DestinationId, DateTimeOffset CreatedAt)
{
  public static RouteResponse From(DomainRoute route) => new(route.Id, route.ProjectId, route.SourceId, route.DestinationId, route.CreatedAt);
}
