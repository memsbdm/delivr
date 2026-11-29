namespace Delivr.Application.Abstractions.Authorization;

public interface ICurrentOrganization
{
  Task<Guid?> GetOrganizationId(CancellationToken cancellationToken);
}
