using System.Diagnostics;
using Delivr.Infrastructure.Observability;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Console;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Delivr.Api.Observability;

public static class ObservabilityExtensions
{
  private const string ServiceName = "Delivr.Api";

  public static WebApplicationBuilder AddObservability(this WebApplicationBuilder builder)
  {
    // Framework diagnostics can embed request paths (including ingress credentials), SQL
    // parameters, URLs, and exception messages. A deployment's verbose log settings must
    // not bypass the reviewed application-only logging boundary, on any provider.
    builder.Services.PostConfigure<LoggerFilterOptions>(options =>
    {
      options.Rules.Clear();
      options.Rules.Add(new LoggerFilterRule(null, null, LogLevel.Information, (_, category, _) => category is
          "Delivr.Infrastructure.Outbound.DeliveryWorker" or
          "Delivr.Infrastructure.Persistence.RetentionCleanupWorker" or
          "Delivr.Infrastructure.Persistence.HistoryNotificationListener"));
    });
    builder.Services.PostConfigure<SimpleConsoleFormatterOptions>(options => options.IncludeScopes = false);
    builder.Services.PostConfigure<JsonConsoleFormatterOptions>(options => options.IncludeScopes = false);
    builder.Services.PostConfigure<ConsoleFormatterOptions>(options => options.IncludeScopes = false);
    builder.Services.PostConfigure<OpenTelemetryLoggerOptions>(options => options.IncludeScopes = false);
    var endpoint = builder.Configuration.GetValue<Uri>("OpenTelemetry:OtlpEndpoint");
    if (endpoint is null)
    {
      return builder;
    }

    var resourceBuilder = ResourceBuilder.CreateDefault()
        .AddService(ServiceName);

    builder.Logging.AddOpenTelemetry(logging =>
    {
      logging.SetResourceBuilder(resourceBuilder);
      logging.IncludeFormattedMessage = true;
      logging.IncludeScopes = false;
      logging.AddOtlpExporter(exporter => exporter.Endpoint = endpoint);
    });

    builder.Services
        .AddOpenTelemetry()
        .ConfigureResource(resource => resource.AddService(ServiceName))
        .WithTracing(tracing => tracing
            .AddSource(OperationalTelemetry.Name)
            .AddOtlpExporter(exporter => exporter.Endpoint = endpoint))
        .WithMetrics(metrics => metrics
            .AddMeter(OperationalTelemetry.Name)
            .AddOtlpExporter(exporter => exporter.Endpoint = endpoint));

    return builder;
  }

  public static WebApplication UsePrivacySafeTelemetry(this WebApplication app)
  {
    app.Use(async (context, next) =>
    {
      var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "unmatched";
      var method = context.Request.Method is "GET" or "POST" or "PUT" or "DELETE" or "PATCH" or "HEAD" or "OPTIONS"
          ? context.Request.Method : "OTHER";
      using var activity = OperationalTelemetry.Start("http.request");
      activity?.SetTag("http.route", route);
      activity?.SetTag("http.request.method", method);
      var start = Stopwatch.GetTimestamp();
      var status = 500;
      try
      {
        await next(context);
        status = context.Response.StatusCode;
      }
      finally
      {
        activity?.SetTag("http.response.status_code", status);
        if (status >= 500) activity?.SetStatus(ActivityStatusCode.Error);
        OperationalTelemetry.HttpDuration.Record(Stopwatch.GetElapsedTime(start).TotalSeconds,
            new("http.route", route), new("http.request.method", method), new("http.response.status_code", status));
      }
    });
    return app;
  }
}
