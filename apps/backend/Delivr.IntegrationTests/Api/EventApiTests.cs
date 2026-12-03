using System.Net;
using System.Net.Http.Json;
using System.Text;
using Delivr.Api.Features.Events;
using Delivr.Application.Abstractions.Outbound;
using Delivr.Application.Features.Deliveries;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using Delivr.Infrastructure.Outbound;
using Delivr.Infrastructure.Persistence;
using Delivr.Infrastructure.Security;
using Delivr.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using EventDetailResponse = Delivr.Api.Features.Events.GetEventEndpoint.Response;
using EventPageResponse = Delivr.Application.Features.Events.EventPage;

namespace Delivr.IntegrationTests.Api;

[Collection(PostgreSqlTestGroup.Name)]
public sealed class EventApiTests(PostgreSqlFixture postgreSql)
{
  [Fact]
  public async Task DeliveryPreservesContentAndPersistsAttemptsBeforeIoAndAcrossRetry()
  {
    await using var factory = await CreateFactory();
    var source = await Seed(factory);
    var received = 0;
    await using var receiver = await ControlledReceiver.Start(async context =>
    {
      await using var scope = factory.Services.CreateAsyncScope();
      var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
      var started = await db.Attempts.SingleAsync(value => value.FinishedAt == null);
      Assert.Equal("Started", started.Outcome);
      Assert.Equal("Processing", (await db.Deliveries.SingleAsync()).Status);
      using var body = new MemoryStream();
      await context.Request.Body.CopyToAsync(body);
      Assert.Equal(new byte[] { 0, 255, 13, 10, 65 }, body.ToArray());
      Assert.Equal("application/x-fictional; charset=utf-8", context.Request.ContentType);
      Assert.False(context.Request.Headers.ContainsKey("Authorization"));
      Assert.False(context.Request.Headers.ContainsKey("X-Event-Type"));
      Assert.False(context.Request.Headers.ContainsKey("Cookie"));
      Assert.StartsWith("DelivR/", context.Request.Headers.UserAgent.ToString());
      context.Response.StatusCode = ++received == 1 ? 429 : 204;
      if (received == 1)
      {
        context.Response.Headers.RetryAfter = "17";
        context.Response.Headers["X-Request-Id"] = new string('r', 2000);
        context.Response.Headers.SetCookie = "secret=do-not-retain";
        await context.Response.WriteAsync(new string('é', 5000));
      }
    });
    using var processingFactory = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        services.AddHttpClient<IOutboundDelivery, HttpOutboundDelivery>()
            .ConfigurePrimaryHttpMessageHandler(receiver.Connect)));
    await using (var scope = processingFactory.Services.CreateAsyncScope())
    {
      var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
      var destination = await db.Destinations.SingleAsync();
      destination.Update(destination.Name, DestinationUrl.Create(receiver.Url).AsT0);
      await db.SaveChangesAsync();
    }
    using var client = processingFactory.CreateClient();
    using var request = new HttpRequestMessage(HttpMethod.Post, $"/ingress/{source.RoutingKey.Value}");
    request.Content = new ByteArrayContent([0, 255, 13, 10, 65]);
    request.Content.Headers.TryAddWithoutValidation("Content-Type", "application/x-fictional; charset=utf-8");
    request.Headers.Add("Authorization", "Bearer do-not-forward");
    request.Headers.Add("X-Event-Type", "fictional");
    var accepted = (await (await client.SendAsync(request)).Content.ReadFromJsonAsync<IngestEventEndpoint.Response>())!;
    // Simulate an upgrade with a Pending Delivery already stored by #7.
    await using (var scope = processingFactory.Services.CreateAsyncScope())
    {
      var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
      var migrator = db.GetService<IMigrator>();
      await migrator.MigrateAsync("20261203160716_AddEventsAndDeliveries");
      await migrator.MigrateAsync();
    }
    await Login(client);
    await Process(processingFactory);
    var first = (await client.GetFromJsonAsync<EventDetailResponse>($"/api/events/{accepted.EventId}"))!;
    var delivery = Assert.Single(first.Deliveries);
    Assert.Equal("Retrying", delivery.Status);
    var attempt = Assert.Single(delivery.Attempts);
    Assert.Equal(429, attempt.StatusCode);
    Assert.Equal(4096, Convert.FromBase64String(attempt.ResponseExcerptBase64).Length);
    Assert.DoesNotContain("set-cookie", attempt.ResponseHeaders.Keys);
    Assert.Equal(1024, attempt.ResponseHeaders["x-request-id"].Length);
    var clock = (FakeTimeProvider)processingFactory.Services.GetRequiredService<TimeProvider>();
    Assert.Equal(clock.GetUtcNow().AddSeconds(17), delivery.NextAttemptAt);
    Assert.False(await Process(processingFactory));
    clock.Advance(TimeSpan.FromSeconds(17));
    Assert.True(await Process(processingFactory));
    var final = (await client.GetFromJsonAsync<EventDetailResponse>($"/api/events/{accepted.EventId}"))!;
    var completed = Assert.Single(final.Deliveries);
    Assert.Equal("Delivered", completed.Status);
    Assert.Equal(new int?[] { 429, 204 }, completed.Attempts.Select(value => value.StatusCode));
    Assert.Equal(attempt, completed.Attempts[0] with { ResponseHeaders = attempt.ResponseHeaders });
    Assert.Equal(2, received);
    Assert.False(await Process(processingFactory));
    Assert.Single((await client.GetFromJsonAsync<EventPageResponse>("/api/events?status=Delivered"))!.Items);
    Assert.Empty((await client.GetFromJsonAsync<EventPageResponse>("/api/events?status=Retrying"))!.Items);
  }

  private static async Task<bool> Process(WebApplicationFactory<Program> factory)
  {
    await using var scope = factory.Services.CreateAsyncScope();
    return await scope.ServiceProvider.GetRequiredService<ProcessDeliveryHandler>().Handle(CancellationToken.None);
  }

  [Fact]
  public async Task AcceptedEventPreservesRawContentAndSnapshotsRoutesOnlyOnce()
  {
    await using var factory = await CreateFactory();
    var source = await Seed(factory);
    using var client = factory.CreateClient();
    using var request = new HttpRequestMessage(HttpMethod.Post, $"/ingress/{source.RoutingKey.Value}");
    request.Content = new ByteArrayContent([0, 255, 13, 10, 65]);
    request.Content.Headers.ContentType = new("application/octet-stream");
    request.Headers.Add("Idempotency-Key", "invoice-42");
    request.Headers.Add("Authorization", "Bearer do-not-retain");
    request.Headers.Add("X-Event-Type", "invoice.created");
    var response = await client.SendAsync(request);
    Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    var accepted = (await response.Content.ReadFromJsonAsync<IngestEventEndpoint.Response>())!;
    Assert.False(accepted.Duplicate);

    await client.PostAsJsonAsync("/api/login", new { email = "owner@example.com", password = "secret123" });
    var detail = (await client.GetFromJsonAsync<EventDetailResponse>($"/api/events/{accepted.EventId}"))!;
    Assert.Equal(new byte[] { 0, 255, 13, 10, 65 }, Convert.FromBase64String(detail.BodyBase64));
    Assert.Equal("application/octet-stream", detail.ContentType);
    Assert.Equal("invoice.created", detail.Headers["x-event-type"]);
    Assert.DoesNotContain(detail.Headers.Keys, key => key.Equals("Authorization", StringComparison.OrdinalIgnoreCase));
    Assert.Equal("Pending", Assert.Single(detail.Deliveries).Status);

    using var duplicateRequest = new HttpRequestMessage(HttpMethod.Post, $"/ingress/{source.RoutingKey.Value}");
    duplicateRequest.Headers.Add("Idempotency-Key", "invoice-42");
    duplicateRequest.Content = new StringContent("different body", Encoding.UTF8, "text/plain");
    var duplicateResponse = await client.SendAsync(duplicateRequest);
    var duplicate = (await duplicateResponse.Content.ReadFromJsonAsync<IngestEventEndpoint.Response>())!;
    Assert.Equal(accepted.EventId, duplicate.EventId);
    Assert.True(duplicate.Duplicate);
    var page = (await client.GetFromJsonAsync<EventPageResponse>("/api/events"))!;
    Assert.Equal(accepted.EventId, Assert.Single(page.Items).Id);
  }

  [Fact]
  public async Task ConcurrentDuplicatesCreateOneEventAndKeysAreScopedToSource()
  {
    await using var factory = await CreateFactory();
    var source = await Seed(factory);
    using var client = factory.CreateClient();
    var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Send(client, source, "race")));
    Assert.Single(results.Select(result => result.EventId).Distinct());
    Assert.Single(results, result => !result.Duplicate);
    await using var scope = factory.Services.CreateAsyncScope();
    var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var second = new Source(source.ProjectId, SourceName.Create("Other source").AsT0, RoutingKey.Generate());
    context.Add(second);
    await context.SaveChangesAsync();
    var separate = await Send(client, second, "race");
    Assert.NotEqual(results[0].EventId, separate.EventId);
    await Login(client);
    var detail = (await client.GetFromJsonAsync<EventDetailResponse>($"/api/events/{results[0].EventId}"))!;
    Assert.Single(detail.Deliveries);
    Assert.Empty((await client.GetFromJsonAsync<EventDetailResponse>($"/api/events/{separate.EventId}"))!.Deliveries);
  }

  [Fact]
  public async Task HistoryIsScopedFilteredAndCursorStableAtEqualTimestamps()
  {
    await using var factory = await CreateFactory();
    var source = await Seed(factory);
    var other = await Seed(factory, "other@example.com");
    using var client = factory.CreateClient();
    Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/events")).StatusCode);
    var original = new List<Guid>();
    for (var index = 0; index < 3; index++) original.Add((await Send(client, source)).EventId);
    var hidden = await Send(client, other);
    await Login(client);
    var first = (await client.GetFromJsonAsync<EventPageResponse>("/api/events?limit=2"))!;
    Assert.Equal(2, first.Items.Count);
    Assert.NotNull(first.NextCursor);
    var newer = await Send(client, source);
    var second = (await client.GetFromJsonAsync<EventPageResponse>($"/api/events?limit=2&cursor={Uri.EscapeDataString(first.NextCursor)}"))!;
    Assert.Single(second.Items);
    Assert.Null(second.NextCursor);
    Assert.Equal(original.Order(), first.Items.Concat(second.Items).Select(item => item.Id).Order());
    Assert.DoesNotContain(newer.EventId, second.Items.Select(item => item.Id));
    Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/events/{hidden.EventId}")).StatusCode);
    var detail = (await client.GetFromJsonAsync<EventDetailResponse>($"/api/events/{original[0]}"))!;
    var destinationId = Assert.Single(detail.Deliveries).DestinationId;
    var filtered = (await client.GetFromJsonAsync<EventPageResponse>($"/api/events?sourceId={source.Id}&destinationId={destinationId}&status=Pending&from=2026-12-01T12:00:00Z&until=2026-12-01T12:00:01Z"))!;
    Assert.Equal(4, filtered.Items.Count);
    Assert.Empty((await client.GetFromJsonAsync<EventPageResponse>($"/api/events?projectId={other.ProjectId}"))!.Items);
    Assert.Empty((await client.GetFromJsonAsync<EventPageResponse>("/api/events?until=2026-12-01T12:00:00Z"))!.Items);
    Assert.Empty((await client.GetFromJsonAsync<EventPageResponse>($"/api/events?destinationId={Guid.NewGuid()}"))!.Items);
    foreach (var query in new[] { "cursor=bad", "limit=0", "limit=101", "status=Unknown", "from=2026-12-02&until=2026-12-01" })
      Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/events?{query}")).StatusCode);
  }

  [Fact]
  public async Task FanOutIsASnapshotAndZeroActiveRoutesRemainVisible()
  {
    await using var factory = await CreateFactory();
    var source = await Seed(factory);
    using var client = factory.CreateClient();
    await using var scope = factory.Services.CreateAsyncScope();
    var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var second = new Destination(source.ProjectId, DestinationName.Create("Second receiver").AsT0,
        DestinationUrl.Create("https://example.com/second").AsT0, [2], "v1");
    context.AddRange(second, new Route(source.ProjectId, source.Id, second.Id));
    await context.SaveChangesAsync();
    var before = await Send(client, source);
    second.Archive(DateTimeOffset.UtcNow);
    context.Routes.Remove(await context.Routes.SingleAsync(route => route.SourceId == source.Id && route.DestinationId != second.Id));
    await context.SaveChangesAsync();
    var after = await Send(client, source);
    await Login(client);
    Assert.Equal(2, (await client.GetFromJsonAsync<EventDetailResponse>($"/api/events/{before.EventId}"))!.Deliveries.Count);
    Assert.Empty((await client.GetFromJsonAsync<EventDetailResponse>($"/api/events/{after.EventId}"))!.Deliveries);
    Assert.Equal(2, (await client.GetFromJsonAsync<EventPageResponse>("/api/events"))!.Items.Count);
  }

  [Fact]
  public async Task FailedFanOutRollsBackTheEventAndEveryDelivery()
  {
    await using var factory = await CreateFactory();
    var source = await Seed(factory);
    await using var scope = factory.Services.CreateAsyncScope();
    var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await context.Database.ExecuteSqlRawAsync("""
        CREATE FUNCTION reject_delivery() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN RAISE EXCEPTION 'controlled fan-out failure'; END $$;
        CREATE TRIGGER reject_delivery BEFORE INSERT ON "Deliveries" FOR EACH ROW EXECUTE FUNCTION reject_delivery();
        """);
    using var client = factory.CreateClient();
    var failed = await client.PostAsync($"/ingress/{source.RoutingKey.Value}", new StringContent("fictional"));
    Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
    await Login(client);
    Assert.Empty((await client.GetFromJsonAsync<EventPageResponse>("/api/events"))!.Items);
    await context.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_delivery ON \"Deliveries\"; DROP FUNCTION reject_delivery();");
    var accepted = await Send(client, source);
    Assert.Single((await client.GetFromJsonAsync<EventDetailResponse>($"/api/events/{accepted.EventId}"))!.Deliveries);
  }

  [Fact]
  public async Task LimitsAndInactiveRoutingKeysRejectWithoutPersisting()
  {
    await using var factory = await CreateFactory();
    var source = await Seed(factory);
    using var client = factory.CreateClient();
    var maximum = await client.PostAsync($"/ingress/{source.RoutingKey.Value}", new ByteArrayContent(new byte[1024 * 1024]));
    Assert.Equal(HttpStatusCode.Accepted, maximum.StatusCode);
    foreach (var knownLength in new[] { true, false })
    {
      using HttpContent content = knownLength ? new ByteArrayContent(new byte[1024 * 1024 + 1])
          : new StreamContent(new NonSeekableStream(new byte[1024 * 1024 + 1]));
      Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await client.PostAsync($"/ingress/{source.RoutingKey.Value}", content)).StatusCode);
    }
    using var tooMany = new HttpRequestMessage(HttpMethod.Post, $"/ingress/{source.RoutingKey.Value}");
    for (var index = 0; index < 33; index++) tooMany.Headers.Add($"X-Header-{index}", "fictional");
    Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(tooMany)).StatusCode);
    using var tooLarge = new HttpRequestMessage(HttpMethod.Post, $"/ingress/{source.RoutingKey.Value}");
    tooLarge.Headers.Add("X-Request-Id", new string('x', 16 * 1024));
    Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(tooLarge)).StatusCode);
    using var invalidKey = new HttpRequestMessage(HttpMethod.Post, $"/ingress/{source.RoutingKey.Value}");
    invalidKey.Headers.Add("Idempotency-Key", new string('x', 257));
    Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(invalidKey)).StatusCode);
    await using var scope = factory.Services.CreateAsyncScope();
    var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var tracked = await context.Sources.FindAsync(source.Id);
    tracked!.SetEnabled(false);
    await context.SaveChangesAsync();
    var disabled = await client.PostAsync($"/ingress/{source.RoutingKey.Value}", new StringContent("fictional"));
    var unknown = await client.PostAsync("/ingress/unknown", new StringContent("fictional"));
    Assert.Equal(HttpStatusCode.NotFound, disabled.StatusCode);
    Assert.Equal(unknown.StatusCode, disabled.StatusCode);
    Assert.Equal(await unknown.Content.ReadAsStringAsync(), await disabled.Content.ReadAsStringAsync());
    await Login(client);
    Assert.Single((await client.GetFromJsonAsync<EventPageResponse>("/api/events"))!.Items);
  }

  private static Task<HttpResponseMessage> Login(HttpClient client) =>
      client.PostAsJsonAsync("/api/login", new { email = "owner@example.com", password = "secret123" });

  private static async Task<IngestEventEndpoint.Response> Send(HttpClient client, Source source, string? key = null)
  {
    using var request = new HttpRequestMessage(HttpMethod.Post, $"/ingress/{source.RoutingKey.Value}");
    request.Content = new StringContent("fictional content", Encoding.UTF8, "text/plain");
    if (key is not null) request.Headers.Add("Idempotency-Key", key);
    var response = await client.SendAsync(request);
    Assert.True(response.StatusCode == HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());
    return (await response.Content.ReadFromJsonAsync<IngestEventEndpoint.Response>())!;
  }

  private sealed class NonSeekableStream(byte[] bytes) : MemoryStream(bytes)
  {
    public override bool CanSeek => false;
  }

  private async Task<EventFactory> CreateFactory()
  {
    await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(postgreSql.ConnectionString).Options);
    await context.Database.EnsureDeletedAsync();
    await context.Database.MigrateAsync();
    return new(postgreSql.ConnectionString);
  }

  private static async Task<Source> Seed(EventFactory factory, string email = "owner@example.com")
  {
    await using var scope = factory.Services.CreateAsyncScope();
    var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var organization = new Organization();
    var project = new Project(organization.Id, ProjectName.Create("Fictional shop").AsT0);
    // ProjectRepository owns the normalized-name persistence field.
    context.Add(organization);
    await context.SaveChangesAsync();
    var projects = scope.ServiceProvider.GetRequiredService<Delivr.Application.Abstractions.Persistence.IProjectRepository>();
    Assert.True(await projects.TryCreate(project, CancellationToken.None));
    var source = new Source(project.Id, SourceName.Create("Invoices").AsT0, RoutingKey.Generate());
    var destination = new Destination(project.Id, DestinationName.Create("Accounting").AsT0,
        DestinationUrl.Create("https://example.com/webhook").AsT0, [1], "v1");
    context.Add(new User(organization.Id, FullName.Create("Fictional Owner").AsT0, Email.Create(email).AsT0,
        new PasswordHasher().Hash("secret123")));
    context.AddRange(source, destination, new Route(project.Id, source.Id, destination.Id));
    await context.SaveChangesAsync();
    return source;
  }

  private sealed class EventFactory(string connectionString) : WebApplicationFactory<Program>
  {
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
      builder.UseEnvironment("Development");
      builder.UseSetting("ConnectionStrings:Delivr", connectionString);
      builder.ConfigureServices(services =>
      {
        services.RemoveAll<TimeProvider>();
        services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero)));
      });
    }
  }
}
