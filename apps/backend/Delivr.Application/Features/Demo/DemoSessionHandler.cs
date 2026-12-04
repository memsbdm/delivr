using Delivr.Application.Abstractions.Persistence;
using Microsoft.Extensions.Options;
using OneOf;

namespace Delivr.Application.Features.Demo;

public sealed class DemoSessionHandler(IDemoRepository sessions, IOptionsMonitor<DemoOptions> options,
    Func<Abstractions.Security.ISecretProtector> protector, Abstractions.Security.ISigningSecretGenerator secrets)
{
  public Task<DemoState?> Get(Guid sessionId, CancellationToken cancellationToken) =>
      options.CurrentValue.Enabled ? sessions.Get(sessionId, cancellationToken) : Task.FromResult<DemoState?>(null);

  public async Task<OneOf<DemoState, DemoUnavailable, DemoRateLimited>> Start(Guid? sessionId, bool reset,
      string clientAddress, CancellationToken cancellationToken)
  {
    if (!options.CurrentValue.Enabled) return new DemoUnavailable();
    if (sessionId.HasValue && !reset && await sessions.Get(sessionId.Value, cancellationToken) is { } existing)
      return existing;
    var result = await sessions.Create(reset ? sessionId : null, clientAddress, protector().Protect(secrets.Generate()), cancellationToken);
    return result.Match<OneOf<DemoState, DemoUnavailable, DemoRateLimited>>(state => state, limited => limited);
  }

  public async Task<OneOf<bool, DemoUnavailable, InvalidSimulatorMode>> SetMode(Guid sessionId, string mode, CancellationToken cancellationToken)
  {
    if (!options.CurrentValue.Enabled) return new DemoUnavailable();
    if (!SimulatorModes.IsValid(mode)) return new InvalidSimulatorMode();
    return await sessions.SetMode(sessionId, mode, cancellationToken);
  }
}
