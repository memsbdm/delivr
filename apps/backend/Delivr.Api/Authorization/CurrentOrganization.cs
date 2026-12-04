using System.Security.Claims;
using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;

namespace Delivr.Api.Authorization;

public sealed class CurrentOrganization(
    IHttpContextAccessor httpContextAccessor,
    IUserRepository userRepository,
    IDemoRepository demo,
    Microsoft.Extensions.Options.IOptionsMonitor<Delivr.Application.Features.Demo.DemoOptions> options) : ICurrentOrganization
{
  public Task<Guid?> GetOrganizationId(CancellationToken cancellationToken) =>
      GetOrganizationId(httpContextAccessor.HttpContext?.User, cancellationToken);

  public async Task<Guid?> GetOrganizationId(ClaimsPrincipal? principal, CancellationToken cancellationToken)
  {
    if (principal is not null && Features.Demo.Endpoints.SessionId(principal) is { } sessionId)
      return options.CurrentValue.Enabled ? (await demo.Get(sessionId, cancellationToken))?.OrganizationId : null;
    var claim = principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
    if (!Guid.TryParse(claim, out var userId))
    {
      return null;
    }

    return (await userRepository.GetUserById(userId, cancellationToken))?.OrganizationId;
  }
}
