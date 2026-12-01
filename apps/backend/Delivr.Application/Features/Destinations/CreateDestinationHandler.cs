using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Application.Abstractions.Security;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using OneOf;

namespace Delivr.Application.Features.Destinations;

public sealed record CreateDestinationCommand(Guid ProjectId, string? Name, string? Url);

public sealed record CreatedDestination(Destination Destination, string SigningSecret);

public sealed class CreateDestinationHandler(
    ICurrentOrganization currentOrganization,
    IDestinationRepository destinations,
    ISigningSecretGenerator signingSecrets,
    ISecretProtector secretProtector)
{
  public async Task<OneOf<CreatedDestination, InvalidDestinationName, InvalidDestinationUrl, ProjectNotFound, OrganizationAccessDenied>> Handle(
      CreateDestinationCommand command,
      CancellationToken cancellationToken)
  {
    var nameResult = DestinationName.Create(command.Name);
    if (!nameResult.TryPickT0(out var destinationName, out var invalidName)) return invalidName;
    var urlResult = DestinationUrl.Create(command.Url);
    if (!urlResult.TryPickT0(out var destinationUrl, out var invalidUrl)) return invalidUrl;
    var organizationId = await currentOrganization.GetOrganizationId(cancellationToken);
    if (!organizationId.HasValue) return new OrganizationAccessDenied();
    if (!await destinations.ProjectIsActive(organizationId.Value, command.ProjectId, cancellationToken)) return new ProjectNotFound();

    var signingSecret = signingSecrets.Generate();
    var protectedSecret = secretProtector.Protect(signingSecret);
    var destination = new Destination(
        command.ProjectId,
        destinationName,
        destinationUrl,
        protectedSecret.Ciphertext,
        protectedSecret.KeyVersion);
    await destinations.Add(destination, cancellationToken);
    return new CreatedDestination(destination, signingSecret);
  }
}
