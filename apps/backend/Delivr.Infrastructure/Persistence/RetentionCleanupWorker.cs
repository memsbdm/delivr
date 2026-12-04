using Delivr.Application.Abstractions.Persistence;
using Delivr.Infrastructure.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Delivr.Infrastructure.Persistence;

public sealed class RetentionCleanupWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<RetentionCleanupWorker> logger) : BackgroundService
{
  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1), clock);
    while (await timer.WaitForNextTickAsync(stoppingToken))
    {
      try
      {
        await using var scope = scopes.CreateAsyncScope();
        using var activity = OperationalTelemetry.Start("retention.cleanup");
        var demos = await scope.ServiceProvider.GetRequiredService<IDemoRepository>().DeleteExpired(stoppingToken);
        var events = await scope.ServiceProvider.GetRequiredService<IEventRepository>().DeleteExpired(stoppingToken);
        OperationalTelemetry.Deleted.Add(demos, new KeyValuePair<string, object?>("kind", "demo_session"));
        OperationalTelemetry.Deleted.Add(events, new KeyValuePair<string, object?>("kind", "private_event"));
        activity?.SetTag("retention.demo_sessions", demos);
        activity?.SetTag("retention.private_events", events);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        string[] statuses = ["Pending", "Retrying", "Processing", "Paused"];
        var counts = await db.Deliveries.Where(value => statuses.Contains(value.Status)).GroupBy(value => value.Status)
            .Select(group => new { Status = group.Key, Count = group.LongCount() }).ToDictionaryAsync(value => value.Status, value => value.Count, stoppingToken);
        foreach (var status in statuses)
          OperationalTelemetry.QueueDepth.Record(counts.GetValueOrDefault(status), new KeyValuePair<string, object?>("status", status));
        logger.LogInformation("Retention removed {DemoSessions} Demo Sessions and {PrivateEvents} private Events; queue has {Pending} pending, {Retrying} retrying, {Processing} processing and {Paused} paused Deliveries.",
            demos, events, counts.GetValueOrDefault("Pending"), counts.GetValueOrDefault("Retrying"), counts.GetValueOrDefault("Processing"), counts.GetValueOrDefault("Paused"));
      }
      catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
      catch (Exception) { logger.LogError("Retention cleanup failed; the next bounded batch will retry."); }
    }
  }
}
