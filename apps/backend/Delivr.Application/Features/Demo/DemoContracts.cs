using Delivr.Domain.Entities;

namespace Delivr.Application.Features.Demo;

public sealed class DemoOptions
{
  public bool Enabled { get; set; }
}

public sealed record DemoState(Guid SessionId, Guid OrganizationId, Guid ProjectId, string IngressPath,
    DateTimeOffset ExpiresAt, string Mode, int EventCount);
public sealed record DemoUnavailable;
public sealed record DemoRateLimited;
public sealed record DemoScenario(Organization Organization, Project Project, Source Source,
    Destination Destination, Route Route, DemoSession Session);
