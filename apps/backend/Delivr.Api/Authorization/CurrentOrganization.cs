using System.Security.Claims;
using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;

namespace Delivr.Api.Authorization;

public sealed class CurrentOrganization(
    IHttpContextAccessor httpContextAccessor,
    IUserRepository userRepository) : ICurrentOrganization
{
  public Task<Guid?> GetOrganizationId(CancellationToken cancellationToken) =>
      GetOrganizationId(httpContextAccessor.HttpContext?.User, cancellationToken);

  public async Task<Guid?> GetOrganizationId(ClaimsPrincipal? principal, CancellationToken cancellationToken)
  {
    var claim = principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
    if (!Guid.TryParse(claim, out var userId))
    {
      return null;
    }

    return (await userRepository.GetUserById(userId, cancellationToken))?.OrganizationId;
  }
}
