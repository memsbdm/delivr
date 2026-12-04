using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text;
using Delivr.Application.Abstractions.Outbound;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Application.Abstractions.Security;
using Delivr.Application.Features.Deliveries;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using Delivr.Infrastructure.Outbound;
using Delivr.Infrastructure.Persistence;
using Delivr.Infrastructure.Persistence.Repositories;
using Delivr.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Delivr.IntegrationTests.Api;

[Collection(PostgreSqlTestGroup.Name)]
public sealed class ObservabilityTests(PostgreSqlFixture postgreSql)
{
  [Fact]
  public async Task HttpTelemetryAndAllLogProvidersOmitSensitiveContentEvenWithVerboseConfiguration()
  {
    await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(postgreSql.ConnectionString).Options);
    await db.Database.EnsureDeletedAsync();
    await db.Database.MigrateAsync();
    var traces = new TraceExporter();
    var logs = new LogExporter();
    var localLogs = new LocalLogs();
    var metrics = new MetricExporter();
    await using var factory = new TelemetryFactory(postgreSql.ConnectionString, traces, logs, localLogs, metrics);
    using var client = factory.CreateClient();
    using var request = new HttpRequestMessage(HttpMethod.Post, "/ingress/secret-routing-key?token=secret-query")
    {
      Content = new StringContent("secret-payload", Encoding.UTF8, "text/plain")
    };
    request.Headers.Add("Authorization", "Bearer secret-authorization");
    request.Headers.Add("Cookie", "session=secret-cookie");
    request.Headers.Add("webhook-signature", "secret-signature");
    request.Headers.Add("traceparent", "00-0123456789abcdef0123456789abcdef-0123456789abcdef-01");
    request.Headers.Add("tracestate", "vendor=secret-tracestate");
    request.Headers.Add("baggage", "credential=secret-baggage");
    Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(request)).StatusCode);

    var loggerFactory = factory.Services.GetRequiredService<ILoggerFactory>();
    loggerFactory.CreateLogger("Microsoft.EntityFrameworkCore.Database.Command")
        .LogError(new InvalidOperationException("secret-exception"), "SQL parameter {Value}", "secret-parameter");
    var safeLogger = loggerFactory.CreateLogger<HistoryNotificationListener>();
    using (safeLogger.BeginScope("secret-scope")) safeLogger.LogWarning("History invalidation listener disconnected; resynchronizing after reconnect.");

    Assert.Contains(logs.Items, text => text.Contains("resynchronizing", StringComparison.Ordinal));
    Assert.Contains(localLogs.Items, text => text.Contains("resynchronizing", StringComparison.Ordinal));
    Assert.DoesNotContain(logs.Items.Concat(localLogs.Items), text => text.Contains("secret-", StringComparison.Ordinal));
    var http = Assert.Single(traces.Items, item => item.Name == "http.request");
    Assert.Contains("/ingress/{routingKey}", http.Data);
    Assert.Contains("404", http.Data);
    Assert.True(http.Duration > TimeSpan.Zero);
    Assert.DoesNotContain(traces.Items, item => item.Data.Contains("secret-", StringComparison.Ordinal));
    Assert.True(metrics.Reader.Collect());
    Assert.Contains(metrics.Items, item => item.Name == "delivr.http.duration" && item.Value == 1 && item.Tags.Contains("404", StringComparison.Ordinal));
    Assert.DoesNotContain(metrics.Items, item => item.Tags.Contains("secret-", StringComparison.Ordinal));
  }

  [Fact]
  public async Task DeliveryRecoveryAndAutomaticRetentionStayObservableWithoutExportingStoredBodiesOrResponseDiagnostics()
  {
    await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(postgreSql.ConnectionString).Options);
    await db.Database.EnsureDeletedAsync();
    await db.Database.MigrateAsync();
    var status = 503;
    await using var receiver = await ControlledReceiver.Start(async context =>
    {
      context.Response.StatusCode = status;
      context.Response.Headers["x-request-id"] = "secret-response-header";
      await context.Response.WriteAsync("secret-response-excerpt");
    });
    var organization = new Organization();
    db.Add(organization);
    await db.SaveChangesAsync();
    var project = new Project(organization.Id, ProjectName.Create("Telemetry").AsT0);
    await new ProjectRepository(db).TryCreate(project, CancellationToken.None);
    var source = new Source(project.Id, SourceName.Create("Source").AsT0, RoutingKey.Generate());
    var secret = ControlledReceiver.SigningSecrets[0];
    var destination = new Destination(project.Id, DestinationName.Create("Receiver").AsT0,
        DestinationUrl.Create(receiver.Url + "?token=secret-destination-query").AsT0, secret.Ciphertext, secret.KeyVersion);
    db.AddRange(source, destination, new Route(project.Id, source.Id, destination.Id));
    await db.SaveChangesAsync();
    var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero));
    var traces = new TraceExporter();
    var logs = new LogExporter();
    var localLogs = new LocalLogs();
    var metrics = new MetricExporter();
    await using var factory = new TelemetryFactory(postgreSql.ConnectionString, traces, logs, localLogs, metrics, receiver, clock, "Worker");
    using var client = factory.CreateClient();
    Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    // Ingress belongs to the API; this host exercises worker telemetry on persisted work.
    var repository = new EventRepository(db, clock);
    var accepted = (await repository.Ingest(new(source.RoutingKey.Value, Encoding.UTF8.GetBytes("secret-event-body"),
        "text/plain", [], null), deadline.Token)).AsT0;
    await using (var scope = factory.Services.CreateAsyncScope())
    {
      Assert.True(await scope.ServiceProvider.GetRequiredService<ProcessDeliveryHandler>().Handle(deadline.Token));
    }
    clock.Advance(TimeSpan.FromMinutes(1));
    status = 200;
    await using (var scope = factory.Services.CreateAsyncScope())
    {
      Assert.True(await scope.ServiceProvider.GetRequiredService<ProcessDeliveryHandler>().Handle(deadline.Token));
    }
    var history = (await new EventRepository(db, clock).Get(organization.Id, accepted.EventId, deadline.Token))!;
    var delivery = Assert.Single(history.Deliveries);
    Assert.Equal("Delivered", delivery.Status);
    Assert.Equal("secret-response-excerpt", Encoding.UTF8.GetString(Convert.FromBase64String(delivery.Attempts[0].ResponseExcerptBase64)));
    Assert.Equal("secret-response-header", delivery.Attempts[0].ResponseHeaders["x-request-id"]);
    Assert.Contains(traces.Items, item => item.Name == "delivery.complete" && item.Data.Contains(delivery.Id.ToString(), StringComparison.Ordinal));

    Assert.True((await repository.Ingest(new(source.RoutingKey.Value, Encoding.UTF8.GetBytes("secret-second-body"),
        "text/plain", [], null), deadline.Token)).IsT0);
    await using (var scope = factory.Services.CreateAsyncScope())
      Assert.NotNull(await scope.ServiceProvider.GetRequiredService<IDeliveryRepository>().StartNext(deadline.Token));
    clock.Advance(TimeSpan.FromMinutes(1));
    await using (var scope = factory.Services.CreateAsyncScope())
      Assert.Null(await scope.ServiceProvider.GetRequiredService<IDeliveryRepository>().StartNext(deadline.Token));
    Assert.Contains(traces.Items, item => item.Name == "delivery.recover_leases" && item.Data.Contains("[lease.recovered, 1]", StringComparison.Ordinal));

    db.AddRange(Enumerable.Range(0, 70).Select(_ => new Event(source.Id, clock.GetUtcNow(), [1], "text/plain", [], null)));
    await db.SaveChangesAsync(deadline.Token);
    // Drain more than two batches without another minute-long idle delay, even with both features disabled.
    clock.Advance(TimeSpan.FromDays(30));
    var expiredAt = clock.GetUtcNow();
    do
    {
      clock.Advance(TimeSpan.FromMilliseconds(100));
      Assert.True(clock.GetUtcNow() - expiredAt < TimeSpan.FromSeconds(10), "An expired backlog must not wait a minute between small batches.");
      await Task.Delay(10, deadline.Token);
      Assert.True(metrics.Reader.Collect());
    } while (await db.Events.AnyAsync(deadline.Token)
        || !metrics.Items.Any(item => item.Name == "delivr.retention.deleted" && item.Tags.Contains("private_event", StringComparison.Ordinal) && item.Value == 72));
    Assert.Contains(metrics.Items, item => item.Name == "delivr.lease.recoveries" && item.Value == 1);
    Assert.Contains(metrics.Items, item => item.Name == "delivr.delivery.outcomes" && item.Tags.Contains("Delivered", StringComparison.Ordinal) && item.Value == 1);
    Assert.Contains(metrics.Items, item => item.Name == "delivr.attempt.duration" && item.Value > 0);
    Assert.Contains(metrics.Items, item => item.Name == "delivr.retention.deleted" && item.Tags.Contains("private_event", StringComparison.Ordinal) && item.Value == 72);
    Assert.Contains(metrics.Items, item => item.Name == "delivr.queue.depth");
    Assert.DoesNotContain(traces.Items, item => item.Data.Contains("secret-", StringComparison.Ordinal) || item.Data.Contains(ControlledReceiver.SigningSecret, StringComparison.Ordinal));
    Assert.DoesNotContain(logs.Items.Concat(localLogs.Items), item => item.Contains("secret-", StringComparison.Ordinal) || item.Contains(ControlledReceiver.SigningSecret, StringComparison.Ordinal));
    Assert.DoesNotContain(metrics.Items, item => item.Tags.Contains("secret-", StringComparison.Ordinal));
  }

  private sealed class TelemetryFactory(string connectionString, TraceExporter traces, LogExporter logs, LocalLogs localLogs,
      MetricExporter metrics, ControlledReceiver? receiver = null, FakeTimeProvider? clock = null, string role = "Api") : WebApplicationFactory<Program>
  {
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
      builder.UseEnvironment("Production");
      builder.UseSetting("Runtime:Role", role);
      builder.UseSetting("ConnectionStrings:Delivr", connectionString);
      builder.UseSetting("OpenTelemetry:OtlpEndpoint", "http://127.0.0.1:4317");
      builder.UseSetting("Logging:LogLevel:Default", "Trace");
      builder.UseSetting("Logging:LogLevel:Microsoft.AspNetCore", "Trace");
      builder.UseSetting("Logging:OpenTelemetry:IncludeScopes", "true");
      builder.ConfigureLogging(logging =>
      {
        logging.AddProvider(localLogs);
        logging.AddOpenTelemetry(options => options.AddProcessor(new SimpleLogRecordExportProcessor(logs)));
      });
      builder.ConfigureServices(services =>
      {
        services.AddOpenTelemetry().WithTracing(tracing => tracing.AddProcessor(new SimpleActivityExportProcessor(traces)))
            .WithMetrics(meter => meter.AddReader(metrics.Reader));
        if (clock is not null) services.AddSingleton<TimeProvider>(clock);
        if (receiver is not null)
        {
          services.AddSingleton<ISecretProtector>(ControlledReceiver.SecretProtector);
          services.AddHttpClient<IOutboundDelivery, HttpOutboundDelivery>().ConfigurePrimaryHttpMessageHandler(receiver.Connect);
        }
      });
    }
  }

  private sealed class MetricExporter : BaseExporter<Metric>
  {
    public PeriodicExportingMetricReader Reader { get; }
    public ConcurrentQueue<(string Name, string Tags, long Value)> Items { get; } = new();
    public MetricExporter() => Reader = new(this, exportIntervalMilliseconds: int.MaxValue);
    public override ExportResult Export(in Batch<Metric> batch)
    {
      foreach (var metric in batch)
        foreach (ref readonly var point in metric.GetMetricPoints())
        {
          var tags = new List<string>();
          foreach (var tag in point.Tags) tags.Add($"{tag.Key}={tag.Value}");
          Items.Enqueue((metric.Name, string.Join(';', tags), metric.MetricType switch
          {
            MetricType.Histogram => point.GetHistogramCount(),
            MetricType.LongGauge => point.GetGaugeLastValueLong(),
            _ => point.GetSumLong()
          }));
        }
      return ExportResult.Success;
    }
  }

  private sealed class TraceExporter : BaseExporter<Activity>
  {
    public ConcurrentQueue<(string Name, string Data, TimeSpan Duration)> Items { get; } = new();
    public override ExportResult Export(in Batch<Activity> batch)
    {
      foreach (var activity in batch)
        Items.Enqueue((activity.OperationName, string.Join("|", activity.DisplayName, activity.TraceStateString,
            string.Join(";", activity.TagObjects), string.Join(";", activity.Baggage),
            string.Join(";", activity.Events.SelectMany(item => item.Tags))), activity.Duration));
      return ExportResult.Success;
    }
  }

  private sealed class LogExporter : BaseExporter<LogRecord>
  {
    public ConcurrentQueue<string> Items { get; } = new();
    public override ExportResult Export(in Batch<LogRecord> batch)
    {
      foreach (var log in batch)
      {
        var scopes = new List<string>();
        log.ForEachScope((scope, state) => state.Add(scope.Scope?.ToString() ?? ""), scopes);
        Items.Enqueue($"{log.FormattedMessage}|{log.Exception}|{string.Join(';', log.Attributes ?? [])}|{string.Join(';', scopes)}");
      }
      return ExportResult.Success;
    }
  }

  private sealed class LocalLogs : ILoggerProvider
  {
    public ConcurrentQueue<string> Items { get; } = new();
    public ILogger CreateLogger(string categoryName) => new Capture(Items);
    public void Dispose() { }
    private sealed class Capture(ConcurrentQueue<string> items) : ILogger
    {
      public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
      public bool IsEnabled(LogLevel logLevel) => true;
      public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
          items.Enqueue($"{formatter(state, exception)}|{exception}");
    }
  }
}
