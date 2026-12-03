using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Application.Abstractions.Security;
using OneOf;

namespace Delivr.Application.Features.Destinations;

public sealed record RotatedSigningSecret(string SigningSecret, DateTimeOffset? PreviousSecretExpiresAt);
public sealed record InvalidSigningSecretOverlap(string Message);

public sealed class RotateDestinationSigningSecretHandler(ICurrentOrganization currentOrganization,
    IDestinationRepository destinations, ISigningSecretGenerator signingSecrets, ISecretProtector protector, TimeProvider clock)
{
  public async Task<OneOf<RotatedSigningSecret, DestinationNotFound, DestinationArchived, InvalidSigningSecretOverlap, OrganizationAccessDenied>> Handle(
      Guid projectId, Guid destinationId, int? overlapHours, CancellationToken cancellationToken)
  {
    if (overlapHours is < 1 or > 168)
      return new InvalidSigningSecretOverlap("Overlap must be between 1 and 168 hours.");
    var organizationId = await currentOrganization.GetOrganizationId(cancellationToken);
    if (!organizationId.HasValue) return new OrganizationAccessDenied();
    var plaintext = signingSecrets.Generate();
    var expiresAt = overlapHours.HasValue ? clock.GetUtcNow().AddHours(overlapHours.Value) : (DateTimeOffset?)null;
    var destination = await destinations.RotateSigningSecret(organizationId.Value, projectId, destinationId,
        protector.Protect(plaintext), expiresAt, cancellationToken);
    if (destination is null) return new DestinationNotFound();
    if (destination.IsArchived) return new DestinationArchived();
    return new RotatedSigningSecret(plaintext, expiresAt);
  }
}
