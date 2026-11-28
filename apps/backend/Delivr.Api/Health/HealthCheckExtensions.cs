using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Delivr.Infrastructure.Persistence;

namespace Delivr.Api.Health;

public static class HealthCheckExtensions
{
  private const string LiveTag = "live";
  private const string ReadyTag = "ready";

  public static IServiceCollection AddApiHealthChecks(this IServiceCollection services)
  {
    services
        .AddHealthChecks()
        .AddCheck("self", () => HealthCheckResult.Healthy(), tags: [LiveTag])
        .AddDbContextCheck<AppDbContext>("database", tags: [ReadyTag]);

    return services;
  }

  public static WebApplication MapApiHealthChecks(this WebApplication app)
  {
    app.MapHealthChecks("/health/live", new HealthCheckOptions
    {
      Predicate = registration => registration.Tags.Contains(LiveTag)
    });
    app.MapHealthChecks("/health/ready", new HealthCheckOptions
    {
      Predicate = registration => registration.Tags.Contains(ReadyTag)
    });

    return app;
  }
}
