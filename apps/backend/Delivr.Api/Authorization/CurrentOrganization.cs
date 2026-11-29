using System.Security.Claims;
using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;

namespace Delivr.Api.Authorization;

public sealed class CurrentOrganization(
    IHttpContextAccessor httpContextAccessor,
    IUserRepository userRepository) : ICurrentOrganization
{
  public async Task<Guid?> GetOrganizationId(CancellationToken cancellationToken)
  {
    var claim = httpContextAccessor.HttpContext?.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
    if (!Guid.TryParse(claim, out var userId))
    {
      return null;
    }

    return (await userRepository.GetUserById(userId, cancellationToken))?.OrganizationId;
  }
}
