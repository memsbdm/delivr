using Delivr.Application.Features.Demo;
using OneOf;

namespace Delivr.Application.Abstractions.Persistence;

public interface IDemoRepository
{
  Task<DemoState?> Get(Guid sessionId, CancellationToken cancellationToken);
  Task<OneOf<DemoState, DemoRateLimited>> Create(Guid? resetSessionId, string clientAddress,
      Security.ProtectedSecret signingSecret, CancellationToken cancellationToken);
  Task<bool> SetMode(Guid sessionId, string mode, CancellationToken cancellationToken);
  Task<int> DeleteExpired(CancellationToken cancellationToken);
}
