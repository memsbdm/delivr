using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using OneOf;

namespace Delivr.Application.Features.Destinations;

public sealed record ListDestinationsCommand(Guid ProjectId, bool IncludeArchived);

public sealed class ListDestinationsHandler(ICurrentOrganization currentOrganization, IDestinationRepository destinations)
{
  public async Task<OneOf<IReadOnlyList<Destination>, ProjectNotFound, OrganizationAccessDenied>> Handle(
      ListDestinationsCommand command,
      CancellationToken cancellationToken)
  {
    var organizationId = await currentOrganization.GetOrganizationId(cancellationToken);
    if (!organizationId.HasValue) return new OrganizationAccessDenied();
    if (!await destinations.ProjectIsActive(organizationId.Value, command.ProjectId, cancellationToken)) return new ProjectNotFound();
    return OneOf<IReadOnlyList<Destination>, ProjectNotFound, OrganizationAccessDenied>.FromT0(
        await destinations.List(organizationId.Value, command.ProjectId, command.IncludeArchived, cancellationToken));
  }
}
