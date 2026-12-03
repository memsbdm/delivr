using Delivr.Application.Features.Deliveries;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Delivr.Infrastructure.Outbound;

public sealed class DeliveryWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<DeliveryWorker> logger,
    IOptions<DeliveryOptions> options) : BackgroundService
{
  protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
      Task.WhenAll(Enumerable.Range(0, options.Value.MaxConcurrency).Select(_ => Process(stoppingToken)));

  private async Task Process(CancellationToken stoppingToken)
  {
    while (!stoppingToken.IsCancellationRequested)
    {
      try
      {
        await using var scope = scopes.CreateAsyncScope();
        if (await scope.ServiceProvider.GetRequiredService<ProcessDeliveryHandler>().Handle(stoppingToken)) continue;
      }
      catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
      {
        break;
      }
      catch (Exception)
      {
        // Exception details may contain a Destination URL or sensitive response content.
        logger.LogError("Delivery processing failed; unfinished Attempts will recover after lease expiry.");
      }
      await Task.Delay(TimeSpan.FromSeconds(1), clock, stoppingToken);
    }
  }
}
