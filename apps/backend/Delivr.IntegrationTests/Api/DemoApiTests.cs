using System.Net;
using System.Net.Http.Json;
using System.Threading.Channels;
using Delivr.Api.Features.Events;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Application.Abstractions.Security;
using Delivr.Application.Features.Deliveries;
using Delivr.Application.Features.Demo;
using Delivr.Application.Features.Events;
using Delivr.Infrastructure.Outbound;
using Delivr.Infrastructure.Persistence;
using Delivr.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Delivr.IntegrationTests.Api;

[Collection(PostgreSqlTestGroup.Name)]
public sealed class DemoApiTests(PostgreSqlFixture postgreSql)
{
  [Fact]
  public async Task VisitorsReceiveIsolatedSessionsAndCannotConfigureArbitraryDestinations()
  {
    await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(postgreSql.ConnectionString).Options);
    await db.Database.EnsureDeletedAsync();
    await db.Database.MigrateAsync();
    await using var factory = new DemoFactory(postgreSql.ConnectionString);
    using var first = factory.CreateClient();
    using var second = factory.CreateClient();
    var response = await first.PostAsync("/api/demo/session", null);
    Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    var session = (await response.Content.ReadFromJsonAsync<DemoState>())!;
    var other = await second.PostAsync("/api/demo/session", null);
    Assert.Equal(HttpStatusCode.OK, other.StatusCode);
    Assert.NotEqual(session.OrganizationId, (await other.Content.ReadFromJsonAsync<DemoState>())!.OrganizationId);
    var resumed = await first.PostAsync("/api/demo/session", null);
    var resumedState = (await resumed.Content.ReadFromJsonAsync<DemoState>())!;
    Assert.Equal(session.SessionId, resumedState.SessionId);
    Assert.InRange((resumedState.ExpiresAt - session.ExpiresAt).Duration(), TimeSpan.Zero, TimeSpan.FromMicroseconds(1));
    Assert.False(resumed.Headers.Contains("Set-Cookie"));
    var cookie = response.Headers.GetValues("Set-Cookie").Single();
    Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
    Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
    var expiry = Microsoft.Net.Http.Headers.SetCookieHeaderValue.Parse(cookie).Expires!.Value;
    Assert.InRange(expiry - DateTimeOffset.UtcNow, TimeSpan.FromHours(23.99), TimeSpan.FromHours(24));
    var accepted = await first.PostAsJsonAsync(session.IngressPath, new { type = "fictional.payment", amount = 42 });
    Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
    var eventId = (await accepted.Content.ReadFromJsonAsync<IngestEventEndpoint.Response>())!.EventId;
    Assert.Equal(HttpStatusCode.OK, (await first.GetAsync($"/api/events/{eventId}")).StatusCode);
    Assert.Equal(HttpStatusCode.NotFound, (await second.GetAsync($"/api/events/{eventId}")).StatusCode);
    Assert.Equal(HttpStatusCode.Forbidden, (await first.PostAsJsonAsync("/api/projects", new { name = "Escape" })).StatusCode);
    Assert.Equal(HttpStatusCode.Forbidden, (await first.PostAsJsonAsync($"/api/projects/{session.ProjectId}/destinations",
        new { name = "Escape", url = "https://example.com" })).StatusCode);
    using var crossSite = new HttpRequestMessage(HttpMethod.Post, "/api/demo/reset");
    crossSite.Headers.Add("Origin", "https://foreign.example");
    Assert.Equal(HttpStatusCode.Forbidden, (await first.SendAsync(crossSite)).StatusCode);
  }

  [Fact]
  public async Task RatesAndConcurrentQuotaApplyToRealIngressAndDuplicatesDoNotConsumeEvents()
  {
    await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(postgreSql.ConnectionString).Options);
    await db.Database.EnsureDeletedAsync();
    await db.Database.MigrateAsync();
    var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
    await using var factory = new DemoFactory(postgreSql.ConnectionString, clock);
    using var client = factory.CreateClient();
    await client.PostAsync("/api/demo/session", null);
    var session = (await client.GetFromJsonAsync<DemoState>("/api/demo/session"))!;
    async Task<HttpResponseMessage> Send(string? key = null)
    {
      var request = new HttpRequestMessage(HttpMethod.Post, session.IngressPath) { Content = JsonContent.Create(new { type = "fictional.payment" }) };
      if (key is not null) request.Headers.Add("Idempotency-Key", key);
      return await client.SendAsync(request);
    }
    for (var index = 0; index < 10; index++) Assert.Equal(HttpStatusCode.Accepted, (await Send($"initial-{index}")).StatusCode);
    Assert.Equal(HttpStatusCode.TooManyRequests, (await Send()).StatusCode);
    Assert.Equal(HttpStatusCode.TooManyRequests, (await Send("initial-0")).StatusCode);
    for (var batch = 0; batch < 9; batch++)
    {
      clock.Advance(TimeSpan.FromMinutes(1));
      var count = batch == 8 ? 9 : 10;
      for (var index = 0; index < count; index++) Assert.Equal(HttpStatusCode.Accepted, (await Send()).StatusCode);
    }
    clock.Advance(TimeSpan.FromMinutes(1));
    var responses = await Task.WhenAll(Enumerable.Range(0, 12).Select(index => Send($"last-{index}")));
    var winner = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Accepted);
    Assert.Equal(11, responses.Count(response => response.StatusCode == HttpStatusCode.TooManyRequests));
    var duplicate = await Send($"last-{Array.IndexOf(responses, winner)}");
    Assert.Equal(HttpStatusCode.Accepted, duplicate.StatusCode);
    Assert.True((await duplicate.Content.ReadFromJsonAsync<IngestEventEndpoint.Response>())!.Duplicate);
    Assert.Equal(HttpStatusCode.TooManyRequests, (await Send()).StatusCode);
    Assert.Equal(100, (await client.GetFromJsonAsync<DemoState>("/api/demo/session"))!.EventCount);
    Assert.Equal(100, (await client.GetFromJsonAsync<EventStatistics>("/api/events/statistics"))!.EventCount);
  }

  [Theory]
  [InlineData("200", "Delivered", 200)]
  [InlineData("400", "Failed", 400)]
  [InlineData("500", "Retrying", 500)]
  [InlineData("timeout", "Retrying", null)]
  [InlineData("retry-after", "Retrying", 429)]
  public async Task SimulatorUsesRealQueueAttemptsAndRetryPolicy(string mode, string expectedStatus, int? code)
  {
    await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(postgreSql.ConnectionString).Options);
    await db.Database.EnsureDeletedAsync();
    await db.Database.MigrateAsync();
    var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
    await using var factory = new DemoFactory(postgreSql.ConnectionString, mode == "500" ? clock : null);
    using var client = factory.CreateClient();
    var session = (await (await client.PostAsync("/api/demo/session", null)).Content.ReadFromJsonAsync<DemoState>())!;
    Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync("/api/demo/simulator", new { mode })).StatusCode);
    var accepted = (await (await client.PostAsJsonAsync(session.IngressPath, new { type = "fictional.payment" })).Content.ReadFromJsonAsync<IngestEventEndpoint.Response>())!;
    await using var scope = factory.Services.CreateAsyncScope();
    Assert.True(await scope.ServiceProvider.GetRequiredService<ProcessDeliveryHandler>().Handle(CancellationToken.None));
    var detail = (await client.GetFromJsonAsync<GetEventEndpoint.Response>($"/api/events/{accepted.EventId}"))!;
    var delivery = Assert.Single(detail.Deliveries);
    Assert.Equal(expectedStatus, delivery.Status);
    var attempt = Assert.Single(delivery.Attempts);
    Assert.Equal(code, attempt.StatusCode);
    if (mode == "timeout") Assert.Equal("timeout", attempt.Error);
    if (mode == "retry-after")
    {
      Assert.Equal("30", attempt.ResponseHeaders["retry-after"]);
      Assert.InRange((delivery.NextAttemptAt!.Value - attempt.FinishedAt!.Value).TotalSeconds, 29, 31);
    }
    if (mode == "500")
    {
      Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync("/api/demo/simulator", new { mode = "200" })).StatusCode);
      clock.SetUtcNow(delivery.NextAttemptAt!.Value);
      await using var retryScope = factory.Services.CreateAsyncScope();
      Assert.True(await retryScope.ServiceProvider.GetRequiredService<ProcessDeliveryHandler>().Handle(CancellationToken.None));
      var recovered = (await client.GetFromJsonAsync<GetEventEndpoint.Response>($"/api/events/{accepted.EventId}"))!;
      var completed = Assert.Single(recovered.Deliveries);
      Assert.Equal("Delivered", completed.Status);
      Assert.Equal(2, completed.Attempts.Count);
      Assert.Contains(completed.Attempts, value => value.StatusCode == 500);
      Assert.Contains(completed.Attempts, value => value.StatusCode == 200);
    }
    Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/demo/simulator", new { mode = "https://example.com" })).StatusCode);
  }

  [Fact]
  public async Task ResetRevokesOldIngressAndExpiryDeletesOnlyExpiredOrganizations()
  {
    await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(postgreSql.ConnectionString).Options);
    await db.Database.EnsureDeletedAsync();
    await db.Database.MigrateAsync();
    var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
    await using var factory = new DemoFactory(postgreSql.ConnectionString, clock);
    using var client = factory.CreateClient();
    var original = (await (await client.PostAsync("/api/demo/session", null)).Content.ReadFromJsonAsync<DemoState>())!;
    await client.PostAsJsonAsync(original.IngressPath, new { type = "fictional.payment" });
    var resetResponse = await client.PostAsync("/api/demo/reset", null);
    Assert.True(resetResponse.IsSuccessStatusCode, await resetResponse.Content.ReadAsStringAsync());
    var reset = (await resetResponse.Content.ReadFromJsonAsync<DemoState>())!;
    Assert.NotEqual(original.SessionId, reset.SessionId);
    Assert.Equal(0, reset.EventCount);
    Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(original.IngressPath, new { })).StatusCode);
    Assert.Equal(reset.SessionId, (await client.GetFromJsonAsync<DemoState>("/api/demo/session"))!.SessionId);
    clock.Advance(TimeSpan.FromHours(23));
    using var survivor = factory.CreateClient();
    var active = (await (await survivor.PostAsync("/api/demo/session", null)).Content.ReadFromJsonAsync<DemoState>())!;
    clock.Advance(TimeSpan.FromHours(1));
    Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/events")).StatusCode);
    Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(reset.IngressPath, new { })).StatusCode);
    await using var scope = factory.Services.CreateAsyncScope();
    Assert.InRange(await scope.ServiceProvider.GetRequiredService<IDemoRepository>().DeleteExpired(CancellationToken.None), 0, 1);
    Assert.False(await db.Organizations.AnyAsync(value => value.Id == reset.OrganizationId || value.Id == original.OrganizationId));
    Assert.True(await db.Organizations.AnyAsync(value => value.Id == active.OrganizationId));
    Assert.Equal(HttpStatusCode.OK, (await survivor.GetAsync("/api/events")).StatusCode);
  }

  [Fact]
  public async Task KillSwitchStopsProvisioningAndExistingIngressAcrossApiInstances()
  {
    await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(postgreSql.ConnectionString).Options);
    await db.Database.EnsureDeletedAsync();
    await db.Database.MigrateAsync();
    await using var enabled = new DemoFactory(postgreSql.ConnectionString);
    using var client = enabled.CreateClient();
    var state = (await (await client.PostAsync("/api/demo/session", null)).Content.ReadFromJsonAsync<DemoState>())!;
    await using var disabled = new DemoFactory(postgreSql.ConnectionString, enabled: false);
    using var stopped = disabled.CreateClient();
    Assert.Equal(HttpStatusCode.ServiceUnavailable, (await stopped.PostAsync("/api/demo/session", null)).StatusCode);
    Assert.Equal(HttpStatusCode.NotFound, (await stopped.PostAsJsonAsync(state.IngressPath, new { })).StatusCode);
  }

  [Fact]
  public async Task IpLimitsSurviveNewSessionsAndReset()
  {
    await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(postgreSql.ConnectionString).Options);
    await db.Database.EnsureDeletedAsync();
    await db.Database.MigrateAsync();
    var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
    await using var factory = new DemoFactory(postgreSql.ConnectionString, clock);
    for (var visitor = 0; visitor < 5; visitor++)
    {
      using var client = factory.CreateClient();
      var response = await client.PostAsync("/api/demo/session", null);
      Assert.Equal(HttpStatusCode.OK, response.StatusCode);
      var session = (await response.Content.ReadFromJsonAsync<DemoState>())!;
      if (visitor < 3)
        for (var index = 0; index < 10; index++)
          Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync(session.IngressPath, new { })).StatusCode);
      else
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync(session.IngressPath, new { })).StatusCode);
      if (visitor == 4)
      {
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsync("/api/demo/reset", null)).StatusCode);
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync(session.IngressPath, new { })).StatusCode);
      }
    }
    using var sixth = factory.CreateClient();
    Assert.Equal(HttpStatusCode.TooManyRequests, (await sixth.PostAsync("/api/demo/session", null)).StatusCode);
  }

  [Fact]
  public async Task SignalRIsolatesDemoGroupsAndReconnectResynchronizesThroughHttp()
  {
    await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(postgreSql.ConnectionString).Options);
    await db.Database.EnsureDeletedAsync();
    await db.Database.MigrateAsync();
    await using var factory = new DemoFactory(postgreSql.ConnectionString);
    using var first = factory.CreateClient();
    using var second = factory.CreateClient();
    var firstResponse = await first.PostAsync("/api/demo/session", null);
    var session = (await firstResponse.Content.ReadFromJsonAsync<DemoState>())!;
    var secondResponse = await second.PostAsync("/api/demo/session", null);
    var other = (await secondResponse.Content.ReadFromJsonAsync<DemoState>())!;
    HubConnection Connect(HttpResponseMessage response) => new HubConnectionBuilder().WithUrl("http://localhost/api/realtime", options =>
    {
      options.Transports = HttpTransportType.LongPolling;
      options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
      options.Headers["Cookie"] = response.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
    }).Build();
    await using var connection = Connect(firstResponse);
    await using var otherConnection = Connect(secondResponse);
    var hints = Channel.CreateUnbounded<HistoryHint>();
    var otherHints = Channel.CreateUnbounded<HistoryHint>();
    connection.On<HistoryHint>("HistoryChanged", hint => hints.Writer.TryWrite(hint));
    otherConnection.On<HistoryHint>("HistoryChanged", hint => otherHints.Writer.TryWrite(hint));
    await connection.StartAsync(); await connection.InvokeAsync("Subscribe");
    await otherConnection.StartAsync(); await otherConnection.InvokeAsync("Subscribe");
    var accepted = (await (await first.PostAsJsonAsync(session.IngressPath, new { })).Content.ReadFromJsonAsync<IngestEventEndpoint.Response>())!;
    Assert.Equal(accepted.EventId, (await hints.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10))).EventId);
    var foreign = (await (await second.PostAsJsonAsync(other.IngressPath, new { })).Content.ReadFromJsonAsync<IngestEventEndpoint.Response>())!;
    Assert.Equal(foreign.EventId, (await otherHints.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10))).EventId);
    Assert.False(hints.Reader.TryRead(out _)); Assert.False(otherHints.Reader.TryRead(out _));
    await connection.StopAsync();
    await first.PostAsJsonAsync(session.IngressPath, new { });
    await connection.StartAsync(); await connection.InvokeAsync("Subscribe");
    Assert.Equal(2, (await first.GetFromJsonAsync<EventPage>("/api/events"))!.Items.Count);
  }

  private sealed record HistoryHint(Guid? EventId);

  private sealed class DemoFactory(string connectionString, FakeTimeProvider? clock = null, bool enabled = true) : WebApplicationFactory<Program>
  {
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
      builder.UseEnvironment("Development");
      builder.UseSetting("ConnectionStrings:Delivr", connectionString);
      builder.UseSetting("Demo:Enabled", enabled.ToString());
      if (enabled) builder.ConfigureServices(services => services.AddSingleton<ISecretProtector>(ControlledReceiver.SecretProtector));
      builder.ConfigureServices(services => services.Configure<DeliveryOptions>(options => options.Timeout = TimeSpan.FromMilliseconds(100)));
      if (clock is not null) builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(clock));
    }
  }
}
