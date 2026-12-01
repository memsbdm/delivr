using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using OneOf;

namespace Delivr.Application.Features.Routes;

public sealed record CreateRouteCommand(Guid ProjectId, Guid SourceId, Guid DestinationId);

public sealed class CreateRouteHandler(ICurrentOrganization currentOrganization, IRouteRepository routes)
{
  public async Task<OneOf<Route, ProjectNotFound, SourceNotFound, DestinationNotFound, DuplicateRoute, OrganizationAccessDenied>> Handle(
      CreateRouteCommand command, CancellationToken cancellationToken)
  {
    var organizationId = await currentOrganization.GetOrganizationId(cancellationToken);
    if (!organizationId.HasValue) return new OrganizationAccessDenied();
    if (!await routes.ProjectIsActive(organizationId.Value, command.ProjectId, cancellationToken)) return new ProjectNotFound();
    if (!await routes.SourceIsActive(organizationId.Value, command.ProjectId, command.SourceId, cancellationToken)) return new SourceNotFound();
    if (!await routes.DestinationIsActive(organizationId.Value, command.ProjectId, command.DestinationId, cancellationToken)) return new DestinationNotFound();
    var route = new Route(command.ProjectId, command.SourceId, command.DestinationId);
    return await routes.Add(route, cancellationToken) == AddRouteResult.Added ? route : new DuplicateRoute();
  }
}
