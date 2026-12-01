using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using OneOf;

namespace Delivr.Application.Features.Destinations;

public sealed record UpdateDestinationCommand(
    Guid ProjectId,
    Guid DestinationId,
    string? Name,
    string? Url);

public sealed class UpdateDestinationHandler(ICurrentOrganization currentOrganization, IDestinationRepository destinations)
{
  public async Task<OneOf<Destination, InvalidDestinationName, InvalidDestinationUrl, DestinationNotFound, DestinationArchived, OrganizationAccessDenied>> Handle(
      UpdateDestinationCommand command,
      CancellationToken cancellationToken)
  {
    var nameResult = DestinationName.Create(command.Name);
    if (!nameResult.TryPickT0(out var destinationName, out var invalidName)) return invalidName;
    var urlResult = DestinationUrl.Create(command.Url);
    if (!urlResult.TryPickT0(out var destinationUrl, out var invalidUrl)) return invalidUrl;
    var organizationId = await currentOrganization.GetOrganizationId(cancellationToken);
    if (!organizationId.HasValue) return new OrganizationAccessDenied();
    var destination = await destinations.GetById(
        organizationId.Value,
        command.ProjectId,
        command.DestinationId,
        cancellationToken);
    if (destination is null) return new DestinationNotFound();
    if (destination.IsArchived) return new DestinationArchived();
    destination.Update(destinationName, destinationUrl);
    await destinations.Update(destination, cancellationToken);
    return destination;
  }
}
