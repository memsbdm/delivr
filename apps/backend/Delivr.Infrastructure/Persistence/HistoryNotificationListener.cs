using System.Threading.Channels;
using Delivr.Application.Abstractions.Realtime;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Delivr.Infrastructure.Persistence;

public sealed class HistoryNotificationListener(
    IConfiguration configuration,
    IHistoryNotifications notifications,
    ILogger<HistoryNotificationListener> logger) : BackgroundService
{
  private NpgsqlConnection? _connection;

  public override async Task StartAsync(CancellationToken cancellationToken)
  {
    // Subscribe before accepting connections; later outages must not stop the HTTP API.
    try { _connection = await Connect(cancellationToken); }
    catch (NpgsqlException) { logger.LogWarning("History invalidation listener unavailable; retrying."); }
    await base.StartAsync(cancellationToken);
  }

  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    while (!stoppingToken.IsCancellationRequested)
    {
      try
      {
        await using var connection = _connection ?? await Connect(stoppingToken);
        _connection = null;
        // A bounded queue coalesces overflow into a full API resync, never silent stale data.
        var hints = Channel.CreateBounded<string>(256);
        var overflow = false;
        connection.Notification += (_, args) =>
        {
          if (!hints.Writer.TryWrite(args.Payload)) overflow = true;
        };
        await notifications.Resynchronize(stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
          await connection.WaitAsync(stoppingToken);
          if (overflow)
          {
            while (hints.Reader.TryRead(out _)) { }
            overflow = false;
            await notifications.Resynchronize(stoppingToken);
          }
          while (hints.Reader.TryRead(out var payload))
          {
            var parts = payload.Split(':');
            if (parts.Length != 2 || !Guid.TryParse(parts[0], out var organizationId)) continue;
            Guid? eventId = Guid.TryParse(parts[1], out var parsed) ? parsed : null;
            await notifications.Changed(organizationId, eventId, stoppingToken);
          }
        }
      }
      catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
      catch (NpgsqlException)
      {
        logger.LogWarning("History invalidation listener disconnected; resynchronizing after reconnect.");
        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
      }
    }
  }

  private async Task<NpgsqlConnection> Connect(CancellationToken cancellationToken)
  {
    var settings = new NpgsqlConnectionStringBuilder(configuration.GetConnectionString("Delivr"))
    {
      ApplicationName = "Delivr.History",
      KeepAlive = 15,
      Pooling = false
    };
    var connection = new NpgsqlConnection(settings.ConnectionString);
    try
    {
      await connection.OpenAsync(cancellationToken);
      await using var command = new NpgsqlCommand("LISTEN delivr_history", connection);
      await command.ExecuteNonQueryAsync(cancellationToken);
      return connection;
    }
    catch
    {
      await connection.DisposeAsync();
      throw;
    }
  }
}
