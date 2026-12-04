using Delivr.Application.Features.Demo;
using Delivr.Domain.ValueObjects;
using OneOf;

namespace Delivr.Application.Abstractions.Persistence;

public interface IDemoRepository
{
  Task<DemoState?> Get(Guid sessionId, CancellationToken cancellationToken);
  Task<OneOf<DemoState, DemoRateLimited>> Create(Guid? resetSessionId, string clientAddress,
      DemoScenario scenario, CancellationToken cancellationToken);
  Task<bool> SetMode(Guid sessionId, SimulatorMode mode, CancellationToken cancellationToken);
  Task<int> DeleteExpired(CancellationToken cancellationToken);
}
