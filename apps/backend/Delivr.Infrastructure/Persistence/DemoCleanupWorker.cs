using Delivr.Application.Abstractions.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Delivr.Infrastructure.Persistence;

public sealed class DemoCleanupWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<DemoCleanupWorker> logger) : BackgroundService
{
  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1), clock);
    while (await timer.WaitForNextTickAsync(stoppingToken))
    {
      try
      {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IDemoRepository>().DeleteExpired(stoppingToken);
      }
      catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
      catch (Exception) { logger.LogError("Demo expiry cleanup failed; the next bounded batch will retry."); }
    }
  }
}
