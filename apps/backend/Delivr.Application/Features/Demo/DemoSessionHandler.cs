using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using Microsoft.Extensions.Options;
using OneOf;

namespace Delivr.Application.Features.Demo;

public sealed class DemoSessionHandler(IDemoRepository sessions, IOptionsMonitor<DemoOptions> options,
    Func<Abstractions.Security.ISecretProtector> protector, Abstractions.Security.ISigningSecretGenerator secrets,
    TimeProvider clock)
{
  public Task<DemoState?> Get(Guid sessionId, CancellationToken cancellationToken) =>
      options.CurrentValue.Enabled ? sessions.Get(sessionId, cancellationToken) : Task.FromResult<DemoState?>(null);

  public async Task<OneOf<DemoState, DemoUnavailable, DemoRateLimited>> Start(Guid? sessionId, bool reset,
      string clientAddress, CancellationToken cancellationToken)
  {
    if (!options.CurrentValue.Enabled) return new DemoUnavailable();
    if (sessionId.HasValue && !reset && await sessions.Get(sessionId.Value, cancellationToken) is { } existing)
      return existing;
    var secret = protector().Protect(secrets.Generate());
    var organization = new Organization();
    var project = new Project(organization.Id, ProjectName.Create("Fictional shop").AsT0);
    var source = new Source(project.Id, SourceName.Create("Fictional payments").AsT0, RoutingKey.Generate());
    var destination = new Destination(project.Id, DestinationName.Create("Destination Simulator").AsT0,
        DestinationUrl.Restore("https://simulator.delivr.invalid/receive"), secret.Ciphertext, secret.KeyVersion,
        SimulatorMode.Create("200").AsT0);
    var session = new DemoSession { OrganizationId = organization.Id, ExpiresAt = clock.GetUtcNow().AddHours(24) };
    var scenario = new DemoScenario(organization, project, source, destination,
        new Route(project.Id, source.Id, destination.Id), session);
    var result = await sessions.Create(reset ? sessionId : null, clientAddress, scenario, cancellationToken);
    return result.Match<OneOf<DemoState, DemoUnavailable, DemoRateLimited>>(state => state, limited => limited);
  }

  public async Task<OneOf<bool, DemoUnavailable, InvalidSimulatorMode>> SetMode(Guid sessionId, string mode, CancellationToken cancellationToken)
  {
    if (!options.CurrentValue.Enabled) return new DemoUnavailable();
    var parsed = SimulatorMode.Create(mode);
    if (parsed.IsT1) return parsed.AsT1;
    return await sessions.SetMode(sessionId, parsed.AsT0, cancellationToken);
  }
}
