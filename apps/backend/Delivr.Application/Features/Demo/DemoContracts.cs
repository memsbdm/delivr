namespace Delivr.Application.Features.Demo;

public sealed class DemoOptions
{
  public bool Enabled { get; set; }
}

public sealed record DemoState(Guid SessionId, Guid OrganizationId, Guid ProjectId, string IngressPath,
    DateTimeOffset ExpiresAt, string Mode, int EventCount);
public sealed record DemoUnavailable;
public sealed record DemoRateLimited;
public sealed record InvalidSimulatorMode;

public static class SimulatorModes
{
  public static bool IsValid(string mode) => mode is "200" or "400" or "500" or "timeout" or "retry-after";
}
