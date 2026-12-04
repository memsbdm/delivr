using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
using Delivr.Api.Features.Destinations;
using Delivr.Api.Features.Events;
using Delivr.Application.Abstractions.Outbound;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Application.Abstractions.Security;
using Delivr.Application.Features.Deliveries;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using Delivr.Infrastructure.Outbound;
using Delivr.Infrastructure.Persistence;
using Delivr.Infrastructure.Security;
using Delivr.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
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
  public async Task StatisticsRequireAuthenticationAndReturnEmptyScopedMetrics()
  {
    await using var factory = await CreateFactory();
    using var client = factory.CreateClient();
    Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/events/statistics")).StatusCode);
    await Seed(factory);
    await Login(client);
    var empty = (await client.GetFromJsonAsync<Delivr.Application.Features.Events.EventStatistics>("/api/events/statistics"))!;
    Assert.Equal(0, empty.EventCount);
    Assert.Equal(0, empty.DeliveryCount);
    Assert.Equal(0, empty.AttemptCount);
    Assert.Equal(0, empty.QueueDepth);
    Assert.Null(empty.SuccessRate);
    Assert.Null(empty.LatencyP50Ms);
    Assert.Null(empty.LatencyP95Ms);
    Assert.Equal(6, empty.Statuses.Count);
    Assert.All(empty.Statuses, status => Assert.Equal(0, status.Count));
    foreach (var query in new[] { "status=Unknown", "from=2026-12-02&until=2026-12-01" })
      Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/events/statistics?{query}")).StatusCode);
    await using var scope = factory.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.ExecuteDeleteAsync();
    Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/events/statistics")).StatusCode);
  }

  [Fact]
  public async Task StatisticsAggregateRetainedHistoryWithoutFanOutDuplicationAndApplyEveryFilter()
  {
    await using var factory = await CreateFactory();
    var source = await Seed(factory);
    var foreign = await Seed(factory, "other@example.com");
    using var client = factory.CreateClient();
    await Send(client, foreign);
    var start = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    Guid destinationId;
    await using (var scope = factory.Services.CreateAsyncScope())
    {
      var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
      var destination = await db.Destinations.SingleAsync(value => value.ProjectId == source.ProjectId);
      destinationId = destination.Id;
      var second = new Destination(source.ProjectId, DestinationName.Create("Second receiver").AsT0,
          DestinationUrl.Create("https://example.com/second").AsT0, [2], "v1");
      var value = new Event(source.Id, start, [], "text/plain", [], null);
      foreach (var (code, duration) in new[] { (204, 10), (200, 20), (400, 40), (503, 100) })
      {
        var delivery = new Delivery(value.Id, code == 503 ? second.Id : destinationId, start);
        var clock = new FakeTimeProvider(start);
        delivery.Start(clock, TimeSpan.FromMinutes(1));
        clock.Advance(TimeSpan.FromMilliseconds(duration));
        delivery.Complete(clock, code, null, [], [], null, 0.5);
        value.Deliveries.Add(delivery);
      }
      var processing = new Delivery(value.Id, destinationId, start);
      processing.Start(new FakeTimeProvider(start), TimeSpan.FromMinutes(1));
      var paused = new Delivery(value.Id, destinationId, start);
      paused.Pause();
      value.Deliveries.AddRange([processing, paused, new Delivery(value.Id, destinationId, start)]);
      // Zero-route Events count unless a Delivery filter requires a matching Delivery.
      db.AddRange(second, value, new Event(source.Id, start, [], "text/plain", [], null),
          new Event(source.Id, start.AddSeconds(-1), [], "text/plain", [], null),
          new Event(source.Id, start.AddSeconds(1), [], "text/plain", [], null));
      await db.SaveChangesAsync();
      // Archived configuration must not hide retained operational history.
      (await db.Sources.FindAsync(source.Id))!.Archive(start);
      await db.SaveChangesAsync();
    }
    await Login(client);
    var period = "from=2026-12-01T13:00:00%2B01:00&until=2026-12-01T13:00:01%2B01:00";
    async Task<Delivr.Application.Features.Events.EventStatistics> Read(string query) =>
        (await client.GetFromJsonAsync<Delivr.Application.Features.Events.EventStatistics>($"/api/events/statistics?{query}"))!;
    var all = await Read(period);
    Assert.Equal(2, all.EventCount);
    Assert.Equal(7, all.DeliveryCount);
    Assert.Equal(5, all.AttemptCount);
    Assert.Equal(2, all.QueueDepth);
    Assert.Equal(2d / 3, all.SuccessRate);
    Assert.Equal(30, all.LatencyP50Ms);
    Assert.Equal(91, all.LatencyP95Ms!.Value, 8);
    Assert.Equal(new long[] { 1, 1, 1, 1, 2, 1 }, all.Statuses.Select(value => value.Count));
    var filtered = await Read($"{period}&projectId={source.ProjectId}&sourceId={source.Id}&destinationId={destinationId}");
    Assert.Equal(1, filtered.EventCount);
    Assert.Equal(6, filtered.DeliveryCount);
    Assert.Equal(4, filtered.AttemptCount);
    Assert.Equal(1, filtered.QueueDepth);
    Assert.Equal(20, filtered.LatencyP50Ms);
    Assert.Equal(38, filtered.LatencyP95Ms!.Value, 8);
    var pausedOnly = await Read($"{period}&status=Paused");
    Assert.Equal(1, pausedOnly.DeliveryCount);
    Assert.Equal(0, pausedOnly.QueueDepth);
    Assert.Null(pausedOnly.SuccessRate);
    Assert.Null(pausedOnly.LatencyP50Ms);
    Assert.Equal(0, (await Read($"{period}&destinationId={destinationId}&status=Retrying")).DeliveryCount);
    Assert.Equal(1, (await Read($"{period}&status=Retrying")).DeliveryCount);
    foreach (var query in new[] { $"sourceId={foreign.Id}", $"projectId={foreign.ProjectId}", $"destinationId={Guid.NewGuid()}",
                 "from=2026-12-01T12:00:00Z&until=2026-12-01T12:00:00Z" })
      Assert.Equal(0, (await Read(query)).EventCount);
  }

  [Fact]
  public async Task RealtimeRequiresAnAuthenticatedSession()
  {
    await using var factory = await CreateFactory();
    using var client = factory.CreateClient();
    Assert.Equal(HttpStatusCode.Unauthorized,
        (await client.PostAsync("/api/realtime/negotiate?negotiateVersion=1", null)).StatusCode);
    await Seed(factory);
    var cookie = (await Login(client)).Headers.GetValues("Set-Cookie").Single().Split(';')[0];
    await using var crossOrigin = RealtimeConnection(factory, cookie, "https://foreign.example");
    await crossOrigin.StartAsync();
    var denied = await Record.ExceptionAsync(() => crossOrigin.InvokeAsync("Subscribe"));
    Assert.True(denied is Microsoft.AspNetCore.SignalR.HubException or OperationCanceledException);
  }

  [Fact]
  public async Task RealtimeInvalidatesOnlyThePersistedOrganizationAndReconnectReadsMissedHistory()
  {
    await using var factory = await CreateFactory();
    var source = await Seed(factory);
    var other = await Seed(factory, "other@example.com");
    await using var secondApi = new EventFactory(postgreSql.ConnectionString);
    using var client = factory.CreateClient();
    using var outsider = factory.CreateClient();
    var cookie = (await Login(client)).Headers.GetValues("Set-Cookie").Single().Split(';')[0];
    var otherCookie = (await outsider.PostAsJsonAsync("/api/login", new { email = "other@example.com", password = "secret123" }))
        .Headers.GetValues("Set-Cookie").Single().Split(';')[0];
    await using var connection = RealtimeConnection(secondApi, cookie);
    await using var otherConnection = RealtimeConnection(factory, otherCookie);
    var hints = Channel.CreateUnbounded<HistoryHint>();
    var otherHints = Channel.CreateUnbounded<HistoryHint>();
    connection.On<HistoryHint>("HistoryChanged", value => hints.Writer.TryWrite(value));
    otherConnection.On<HistoryHint>("HistoryChanged", value => otherHints.Writer.TryWrite(value));
    await connection.StartAsync();
    await connection.InvokeAsync("Subscribe");
    await otherConnection.StartAsync();
    await otherConnection.InvokeAsync("Subscribe");
    // A caller cannot name another Organization's group.
    await Assert.ThrowsAsync<Microsoft.AspNetCore.SignalR.HubException>(
        () => otherConnection.InvokeAsync("Subscribe", Guid.NewGuid()));
    var accepted = await Send(client, source);
    var hint = await hints.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
    Assert.Equal(accepted.EventId, hint.EventId);
    Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/events/{hint.EventId}")).StatusCode);
    Assert.False(otherHints.Reader.TryRead(out _));
    var foreign = await Send(outsider, other);
    Assert.Equal(foreign.EventId, (await otherHints.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10))).EventId);
    Assert.False(hints.Reader.TryRead(out _));
    await connection.StopAsync();
    var missed = await Send(client, source);
    await connection.StartAsync();
    await connection.InvokeAsync("Subscribe");
    var resynchronized = (await client.GetFromJsonAsync<EventPageResponse>("/api/events"))!;
    Assert.Contains(resynchronized.Items, value => value.Id == missed.EventId);
    Assert.DoesNotContain(resynchronized.Items, value => value.Id == foreign.EventId);
    var afterReconnect = await Send(client, source);
    Assert.Equal(afterReconnect.EventId, (await hints.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10))).EventId);
  }

  [Fact]
  public async Task RealtimeResynchronizesAfterDatabaseListenerReconnectAndReauthorizesSubscriptions()
  {
    await using var factory = await CreateFactory();
    var source = await Seed(factory);
    using var client = factory.CreateClient();
    var cookie = (await Login(client)).Headers.GetValues("Set-Cookie").Single().Split(';')[0];
    await using var connection = RealtimeConnection(factory, cookie);
    var resync = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    connection.On("Resynchronize", () => resync.TrySetResult());
    await connection.StartAsync();
    await connection.InvokeAsync("Subscribe");
    await using (var scope = factory.Services.CreateAsyncScope())
    {
      var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
      await db.Database.ExecuteSqlRawAsync("""
          SELECT pg_terminate_backend(pid) FROM pg_stat_activity
          WHERE application_name = 'Delivr.History' AND datname = current_database()
          """);
    }
    var missed = await Send(client, source);
    await resync.Task.WaitAsync(TimeSpan.FromSeconds(15));
    Assert.Contains((await client.GetFromJsonAsync<EventPageResponse>("/api/events"))!.Items, value => value.Id == missed.EventId);
    await connection.StopAsync();
    // The cookie still authenticates, but the persisted User no longer authorizes a group.
    await using (var scope = factory.Services.CreateAsyncScope())
      await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.ExecuteDeleteAsync();
    await connection.StartAsync();
    var denied = await Record.ExceptionAsync(() => connection.InvokeAsync("Subscribe"));
    Assert.True(denied is Microsoft.AspNetCore.SignalR.HubException or OperationCanceledException);
    Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/events")).StatusCode);
  }

  [Fact]
  public async Task RealtimeRefreshesAttemptsPauseResumeRecoveryAndCompletion()
  {
    await using var factory = await CreateFactory();
    var source = await Seed(factory);
    using var client = factory.CreateClient();
    var cookie = (await Login(client)).Headers.GetValues("Set-Cookie").Single().Split(';')[0];
    await using var connection = RealtimeConnection(factory, cookie);
    var hints = Channel.CreateUnbounded<HistoryHint>();
    connection.On<HistoryHint>("HistoryChanged", value => hints.Writer.TryWrite(value));
    await connection.StartAsync();
    await connection.InvokeAsync("Subscribe");
    var accepted = await Send(client, source);
    async Task<Delivr.Application.Features.Events.DeliverySummary> Read(string status, bool wholeOrganization = false)
    {
      Assert.Equal(wholeOrganization ? null : accepted.EventId,
          (await hints.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10))).EventId);
      var delivery = Assert.Single((await client.GetFromJsonAsync<EventDetailResponse>($"/api/events/{accepted.EventId}"))!.Deliveries);
      Assert.Equal(status, delivery.Status);
      var statistics = (await client.GetFromJsonAsync<Delivr.Application.Features.Events.EventStatistics>("/api/events/statistics"))!;
      Assert.Equal(1, statistics.EventCount);
      Assert.Equal(1, statistics.DeliveryCount);
      Assert.Equal(delivery.Attempts.Count, statistics.AttemptCount);
      Assert.Equal(status is "Pending" or "Retrying" ? 1 : 0, statistics.QueueDepth);
      Assert.Equal(1, Assert.Single(statistics.Statuses, value => value.Status == status).Count);
      return delivery;
    }
    var initial = await Read("Pending");
    await using var scope = factory.Services.CreateAsyncScope();
    var repository = scope.ServiceProvider.GetRequiredService<IDeliveryRepository>();
    var processing = (await repository.StartNext(CancellationToken.None))!;
    Assert.Equal("Started", Assert.Single((await Read("Processing")).Attempts).Outcome);
    Assert.True(await repository.Complete(processing, new(503, null, [], [], null), CancellationToken.None));
    Assert.Equal(503, Assert.Single((await Read("Retrying")).Attempts).StatusCode);
    var path = $"/api/projects/{source.ProjectId}/destinations/{initial.DestinationId}/enabled";
    Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(path, new { enabled = false })).StatusCode);
    await Read("Paused", true);
    Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(path, new { enabled = true })).StatusCode);
    await Read("Retrying", true);
    var clock = (FakeTimeProvider)factory.Services.GetRequiredService<TimeProvider>();
    clock.Advance(TimeSpan.FromDays(1));
    processing = (await repository.StartNext(CancellationToken.None))!;
    await Read("Processing");
    clock.Advance(TimeSpan.FromDays(1));
    Assert.Null(await repository.StartNext(CancellationToken.None));
    Assert.Equal("Abandoned", (await Read("Retrying")).Attempts[1].Outcome);
    Assert.False(await repository.Complete(processing, new(204, null, [], [], null), CancellationToken.None));
    clock.Advance(TimeSpan.FromDays(1));
    processing = (await repository.StartNext(CancellationToken.None))!;
    await Read("Processing");
    Assert.True(await repository.Complete(processing, new(204, null, [], [], null), CancellationToken.None));
    Assert.Equal(3, (await Read("Delivered")).Attempts.Count);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task RealtimeIsPublishedOnlyAfterCommitAndDiscardedOnRollback(bool rollback)
  {
    var gate = new CommitGate();
    await using var factory = await CreateFactory(gate);
    var source = await Seed(factory);
    using var client = factory.CreateClient();
    var accepted = await Send(client, source);
    var cookie = (await Login(client)).Headers.GetValues("Set-Cookie").Single().Split(';')[0];
    var path = $"/api/events/{accepted.EventId}";
    var original = Assert.Single((await client.GetFromJsonAsync<EventDetailResponse>(path))!.Deliveries);
    await using var connection = RealtimeConnection(factory, cookie);
    var hints = Channel.CreateUnbounded<HistoryHint>();
    connection.On<HistoryHint>("HistoryChanged", value => hints.Writer.TryWrite(value));
    await connection.StartAsync();
    await connection.InvokeAsync("Subscribe");
    gate.Armed = true;
    var replay = client.PostAsync($"{path}/deliveries/{original.Id}/replay", null);
    await gate.Reached.Task.WaitAsync(TimeSpan.FromSeconds(10));
    try
    {
      Assert.Single((await client.GetFromJsonAsync<EventDetailResponse>(path))!.Deliveries);
      await Task.Delay(250);
      Assert.False(hints.Reader.TryRead(out _));
    }
    finally { gate.Release.TrySetResult(rollback); }
    Assert.Equal(rollback ? HttpStatusCode.InternalServerError : HttpStatusCode.Created, (await replay).StatusCode);
    if (!rollback)
    {
      Assert.Equal(accepted.EventId, (await hints.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10))).EventId);
      Assert.Equal(2, (await client.GetFromJsonAsync<EventDetailResponse>(path))!.Deliveries.Count);
    }
    else
    {
      // A later committed notification is a barrier: a rolled-back Replay must never precede it.
      var marker = await Send(client, source);
      Assert.Equal(marker.EventId, (await hints.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10))).EventId);
      Assert.Single((await client.GetFromJsonAsync<EventDetailResponse>(path))!.Deliveries);
    }
  }

  private sealed class CommitGate : DbTransactionInterceptor
  {
    public bool Armed { get; set; }
    public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource<bool> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public override async ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction,
        TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
      if (!Armed) return result;
      Armed = false;
      Reached.TrySetResult();
      if (await Release.Task.WaitAsync(cancellationToken)) throw new InvalidOperationException("Controlled rollback.");
      return result;
    }
  }

  private sealed record HistoryHint(Guid? EventId);

  private static HubConnection RealtimeConnection(EventFactory factory, string cookie, string? origin = null) =>
      new HubConnectionBuilder().WithUrl("http://localhost/api/realtime", options =>
      {
        options.Transports = HttpTransportType.LongPolling;
        options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
        options.Headers["Cookie"] = cookie;
        if (origin is not null) options.Headers["Origin"] = origin;
      }).Build();

  [Theory]
  [InlineData(204)]
  [InlineData(400)]
  [InlineData(503)]
  public async Task ReplayCreatesIndependentLinkedHistoryWithoutChangingTheOriginal(int statusCode)
  {
    await using var factory = await CreateFactory();
    var source = await Seed(factory);
    using var client = factory.CreateClient();
    var accepted = await Send(client, source);
    for (var number = 1; number <= (statusCode == 503 ? 8 : 1); number++)
    {
      await using var scope = factory.Services.CreateAsyncScope();
      var repository = scope.ServiceProvider.GetRequiredService<IDeliveryRepository>();
      var delivery = (await repository.StartNext(CancellationToken.None))!;
      Assert.True(await repository.Complete(delivery, new(statusCode, null, new() { ["x-request-id"] = "original" },
          Encoding.UTF8.GetBytes("original response"), null), CancellationToken.None));
      ((FakeTimeProvider)factory.Services.GetRequiredService<TimeProvider>()).Advance(TimeSpan.FromDays(1));
    }
    await Login(client);
    var path = $"/api/events/{accepted.EventId}";
    var before = (await client.GetFromJsonAsync<EventDetailResponse>(path))!;
    var original = Assert.Single(before.Deliveries);
    Assert.Equal(statusCode == 204 ? "Delivered" : "Failed", original.Status);
    var replayPath = $"{path}/deliveries/{original.Id}/replay";
    using var anonymous = factory.CreateClient();
    Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync(replayPath, null)).StatusCode);
    await Seed(factory, "other@example.com");
    using var outsider = factory.CreateClient();
    await outsider.PostAsJsonAsync("/api/login", new { email = "other@example.com", password = "secret123" });
    Assert.Equal(HttpStatusCode.NotFound, (await outsider.PostAsync(replayPath, null)).StatusCode);
    Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync(
        $"/api/events/{Guid.NewGuid()}/deliveries/{original.Id}/replay", null)).StatusCode);
    Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"{path}/deliveries/{Guid.NewGuid()}/replay", null)).StatusCode);
    Assert.Equal(HttpStatusCode.Created, (await client.PostAsync(replayPath, null)).StatusCode);
    var after = (await client.GetFromJsonAsync<EventDetailResponse>(path))!;
    Assert.Equal(before.BodyBase64, after.BodyBase64);
    Assert.Equal(System.Text.Json.JsonSerializer.Serialize(original),
        System.Text.Json.JsonSerializer.Serialize(after.Deliveries.Single(value => value.Id == original.Id)));
    var replay = Assert.Single(after.Deliveries, value => value.Id != original.Id);
    Assert.Equal(original.Id, replay.ReplayedFromDeliveryId);
    Assert.Equal(original.DestinationId, replay.DestinationId);
    Assert.Equal("Pending", replay.Status);
    Assert.Empty(replay.Attempts);
    await using (var scope = factory.Services.CreateAsyncScope())
    {
      var repository = scope.ServiceProvider.GetRequiredService<IDeliveryRepository>();
      var claimed = (await repository.StartNext(CancellationToken.None))!;
      Assert.Equal(replay.Id, claimed.Id);
      Assert.Equal(1, Assert.Single(claimed.Attempts).Number);
    }
    // Replay of a Replay links to its immediate parent, even when that parent is processing.
    Assert.Equal(HttpStatusCode.Created, (await client.PostAsync($"{path}/deliveries/{replay.Id}/replay", null)).StatusCode);
    var lineage = (await client.GetFromJsonAsync<EventDetailResponse>(path))!;
    Assert.Single(lineage.Deliveries, value => value.ReplayedFromDeliveryId == replay.Id);
    Assert.Equal(3, lineage.Deliveries.Count);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task ReplayRespectsDestinationPauseAndArchivalIncludingConcurrentChanges(bool archive)
  {
    await using var factory = await CreateFactory();
    var source = await Seed(factory);
    using var client = factory.CreateClient();
    var accepted = await Send(client, source);
    await Login(client);
    var path = $"/api/events/{accepted.EventId}";
    var original = Assert.Single((await client.GetFromJsonAsync<EventDetailResponse>(path))!.Deliveries);
    var destinationPath = $"/api/projects/{source.ProjectId}/destinations/{original.DestinationId}";
    var changes = await Task.WhenAll(
        client.PostAsync($"{path}/deliveries/{original.Id}/replay", null),
        archive ? client.DeleteAsync(destinationPath)
            : client.PutAsJsonAsync($"{destinationPath}/enabled", new { enabled = false }));
    Assert.Equal(HttpStatusCode.Created, changes[0].StatusCode);
    Assert.Equal(HttpStatusCode.OK, changes[1].StatusCode);
    Assert.Equal(HttpStatusCode.Created, (await client.PostAsync($"{path}/deliveries/{original.Id}/replay", null)).StatusCode);
    var paused = (await client.GetFromJsonAsync<EventDetailResponse>(path))!;
    Assert.Equal(3, paused.Deliveries.Count);
    Assert.All(paused.Deliveries, value => Assert.Equal("Paused", value.Status));
    await using (var scope = factory.Services.CreateAsyncScope())
      Assert.Null(await scope.ServiceProvider.GetRequiredService<IDeliveryRepository>().StartNext(CancellationToken.None));
    if (!archive)
    {
      Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"{destinationPath}/enabled", new { enabled = true })).StatusCode);
      var resumed = (await client.GetFromJsonAsync<EventDetailResponse>(path))!;
      Assert.All(resumed.Deliveries, value => Assert.Equal("Pending", value.Status));
    }
    // Retention can remove the Event and the complete Replay lineage in one cascade.
    await using var cleanup = factory.Services.CreateAsyncScope();
    await cleanup.ServiceProvider.GetRequiredService<AppDbContext>().Events.Where(value => value.Id == accepted.EventId).ExecuteDeleteAsync();
    Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path)).StatusCode);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task OwnerCanStillStopQueuedTrafficAfterProjectArchival(bool archiveDestination)
  {
    await using var factory = await CreateFactory();
    var source = await Seed(factory);
    using var client = factory.CreateClient();
    var accepted = await Send(client, source);
    await Login(client);
    var history = (await client.GetFromJsonAsync<EventDetailResponse>($"/api/events/{accepted.EventId}"))!;
    var destination = Assert.Single(history.Deliveries);
    Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/projects/{source.ProjectId}/archive", null)).StatusCode);
    var path = $"/api/projects/{source.ProjectId}/destinations/{destination.DestinationId}";
    var stopped = archiveDestination ? await client.DeleteAsync(path)
        : await client.PutAsJsonAsync($"{path}/enabled", new { enabled = false });
    Assert.Equal(HttpStatusCode.OK, stopped.StatusCode);
    var retained = (await client.GetFromJsonAsync<EventDetailResponse>($"/api/events/{accepted.EventId}"))!;
    Assert.Equal("Paused", Assert.Single(retained.Deliveries).Status);
    Assert.Equal(destination.Id, Assert.Single(retained.Deliveries).Id);
    await using var scope = factory.Services.CreateAsyncScope();
    Assert.Null(await scope.ServiceProvider.GetRequiredService<IDeliveryRepository>().StartNext(CancellationToken.None));
  }

  [Theory]
  [InlineData("destinations")]
  [InlineData("sources")]
  [InlineData("projects")]
  public async Task ArchivalHidesConfigurationButRetainsAuthorizedHistory(string configuration)
  {
    await using var factory = await CreateFactory();
    var source = await Seed(factory);
    var other = await Seed(factory, "other@example.com");
    using var client = factory.CreateClient();
    var accepted = await Send(client, source);
    await Login(client);
    var history = (await client.GetFromJsonAsync<EventDetailResponse>($"/api/events/{accepted.EventId}"))!;
    var destination = Assert.Single(history.Deliveries);
    var list = configuration == "projects" ? "/api/projects" : $"/api/projects/{source.ProjectId}/{configuration}";
    var id = configuration switch { "projects" => source.ProjectId, "sources" => source.Id, _ => destination.DestinationId };
    var path = $"{list}/{id}";
    Task<HttpResponseMessage> Archive(HttpClient caller) => configuration == "projects"
        ? caller.PostAsync($"{path}/archive", null) : caller.DeleteAsync(path);
    Assert.Equal(HttpStatusCode.OK, (await Archive(client)).StatusCode);
    Assert.Equal(HttpStatusCode.OK, (await Archive(client)).StatusCode);
    using var active = await client.GetAsync($"{list}?includeArchived=false");
    Assert.Equal("[]", await active.Content.ReadAsStringAsync());
    using var archived = await client.GetAsync($"{list}?includeArchived=true");
    Assert.Contains(id.ToString(), await archived.Content.ReadAsStringAsync());
    var retained = (await client.GetFromJsonAsync<EventDetailResponse>($"/api/events/{accepted.EventId}"))!;
    Assert.Equal(history.BodyBase64, retained.BodyBase64);
    Assert.Equal(history.SourceName, retained.SourceName);
    Assert.Equal(destination.Id, Assert.Single(retained.Deliveries).Id);
    Assert.Equal(destination.DestinationName, Assert.Single(retained.Deliveries).DestinationName);
    if (configuration == "destinations")
    {
      Assert.Equal("Paused", Assert.Single(retained.Deliveries).Status);
      Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"{path}/enabled", new { enabled = true })).StatusCode);
      var after = await Send(client, source);
      Assert.Empty((await client.GetFromJsonAsync<EventDetailResponse>($"/api/events/{after.EventId}"))!.Deliveries);
    }
    else
      Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/ingress/{source.RoutingKey.Value}", new StringContent("fictional"))).StatusCode);
    var otherAccepted = await Send(client, other);
    Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/events/{otherAccepted.EventId}")).StatusCode);
    using var outsider = factory.CreateClient();
    await outsider.PostAsJsonAsync("/api/login", new { email = "other@example.com", password = "secret123" });
    Assert.Equal(HttpStatusCode.NotFound, (await Archive(outsider)).StatusCode);
    Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/events/{accepted.EventId}")).StatusCode);
  }

  [Fact]
  public async Task DestinationPauseStopsFanOutAndResumesTheSameDelivery()
  {
    await using var factory = await CreateFactory();
    var source = await Seed(factory);
    using var client = factory.CreateClient();
    var accepted = await Send(client, source);
    await Login(client);
    var original = (await client.GetFromJsonAsync<EventDetailResponse>($"/api/events/{accepted.EventId}"))!;
    var delivery = Assert.Single(original.Deliveries);
    var path = $"/api/projects/{source.ProjectId}/destinations/{delivery.DestinationId}/enabled";
    using var anonymous = factory.CreateClient();
    Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PutAsJsonAsync(path, new { enabled = false })).StatusCode);
    var other = await Seed(factory, "other@example.com");
    using var outsider = factory.CreateClient();
    await outsider.PostAsJsonAsync("/api/login", new { email = "other@example.com", password = "secret123" });
    Assert.Equal(HttpStatusCode.NotFound, (await outsider.PutAsJsonAsync(path, new { enabled = false })).StatusCode);
    Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync(
        $"/api/projects/{other.ProjectId}/destinations/{delivery.DestinationId}/enabled", new { enabled = false })).StatusCode);

    Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(path, new { enabled = false })).StatusCode);
    var paused = (await client.GetFromJsonAsync<EventDetailResponse>($"/api/events/{accepted.EventId}"))!;
    Assert.Equal("Paused", Assert.Single(paused.Deliveries).Status);
    var during = await Send(client, source);
    Assert.Empty((await client.GetFromJsonAsync<EventDetailResponse>($"/api/events/{during.EventId}"))!.Deliveries);
    await using (var scope = factory.Services.CreateAsyncScope())
      Assert.Null(await scope.ServiceProvider.GetRequiredService<IDeliveryRepository>().StartNext(CancellationToken.None));

    Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(path, new { enabled = true })).StatusCode);
    var resumed = Assert.Single((await client.GetFromJsonAsync<EventDetailResponse>($"/api/events/{accepted.EventId}"))!.Deliveries);
    Assert.Equal(delivery.Id, resumed.Id);
    Assert.Equal("Pending", resumed.Status);
    Assert.Empty(resumed.Attempts);
    await using (var scope = factory.Services.CreateAsyncScope())
      Assert.Equal(delivery.Id, (await scope.ServiceProvider.GetRequiredService<IDeliveryRepository>().StartNext(CancellationToken.None))!.Id);
    var after = await Send(client, source);
    Assert.Single((await client.GetFromJsonAsync<EventDetailResponse>($"/api/events/{after.EventId}"))!.Deliveries);
  }

  [Fact]
  public async Task SigningSecretRotationIsScopedBoundedAndShownOnlyOnce()
  {
    await using var factory = await CreateFactory();
    var source = await Seed(factory);
    var other = await Seed(factory, "other@example.com");
    Guid destinationId;
    Guid otherDestinationId;
    await using (var scope = factory.Services.CreateAsyncScope())
    {
      var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
      destinationId = await db.Destinations.Where(value => value.ProjectId == source.ProjectId).Select(value => value.Id).SingleAsync();
      otherDestinationId = await db.Destinations.Where(value => value.ProjectId == other.ProjectId).Select(value => value.Id).SingleAsync();
    }
    var path = $"/api/projects/{source.ProjectId}/destinations/{destinationId}";
    string? signatureHeader = null;
    string? webhookId = null;
    string? timestamp = null;
    await using var receiver = await ControlledReceiver.Start(context =>
    {
      signatureHeader = context.Request.Headers["webhook-signature"].ToString();
      webhookId = context.Request.Headers["webhook-id"].ToString();
      timestamp = context.Request.Headers["webhook-timestamp"].ToString();
      context.Response.StatusCode = 204;
      return Task.CompletedTask;
    });
    var clock = (FakeTimeProvider)factory.Services.GetRequiredService<TimeProvider>();
    using var transportFactory = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
    {
      services.AddSingleton<TimeProvider>(clock);
      services.AddHttpClient<IOutboundDelivery, HttpOutboundDelivery>().ConfigurePrimaryHttpMessageHandler(receiver.Connect);
    }));
    await using var workerScope = transportFactory.Services.CreateAsyncScope();
    var destinations = workerScope.ServiceProvider.GetRequiredService<IDestinationRepository>();
    // Keep a stale tracked Destination throughout rotation and revocation.
    _ = await destinations.GetById((await workerScope.ServiceProvider.GetRequiredService<AppDbContext>().Projects
        .SingleAsync(value => value.Id == source.ProjectId)).OrganizationId, source.ProjectId, destinationId, CancellationToken.None);
    var deliveryId = Guid.NewGuid();
    async Task AssertSignatures(params string[] expectedSecrets)
    {
      var secrets = await destinations.GetSigningSecrets(destinationId, clock.GetUtcNow(), CancellationToken.None);
      var result = await workerScope.ServiceProvider.GetRequiredService<IOutboundDelivery>().Send(
          new(deliveryId, Guid.NewGuid(), receiver.Url, [0, 255, 65], "application/octet-stream", secrets), CancellationToken.None);
      Assert.Equal(204, result.StatusCode);
      Assert.Equal(deliveryId.ToString(), webhookId);
      Assert.Equal(clock.GetUtcNow().ToUnixTimeSeconds().ToString(), timestamp);
      var signed = Encoding.UTF8.GetBytes($"{webhookId}.{timestamp}.").Concat(new byte[] { 0, 255, 65 }).ToArray();
      var expected = expectedSecrets.Select(secret => "v1," + Convert.ToBase64String(
          HMACSHA256.HashData(Convert.FromBase64String(secret[6..]), signed))).Order().ToArray();
      Assert.Equal(expected, signatureHeader!.Split(' ').Order().ToArray());
    }
    await AssertSignatures(ControlledReceiver.SigningSecret);
    using var client = factory.CreateClient();
    Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync($"{path}/rotate-signing-secret", new { overlapHours = 1 })).StatusCode);
    await Login(client);
    Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(
        $"/api/projects/{other.ProjectId}/destinations/{otherDestinationId}/rotate-signing-secret", new { overlapHours = 1 })).StatusCode);
    foreach (var hours in new[] { 0, 169 })
      Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"{path}/rotate-signing-secret", new { overlapHours = hours })).StatusCode);
    var response = await client.PostAsJsonAsync($"{path}/rotate-signing-secret", new { overlapHours = 1 });
    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    Assert.True(response.Headers.CacheControl?.NoStore);
    var rotation = (await response.Content.ReadFromJsonAsync<RotateDestinationSigningSecretEndpoint.Response>())!;
    var newSecret = rotation.SigningSecret;
    Assert.Equal(clock.GetUtcNow().AddHours(1), rotation.PreviousSecretExpiresAt);
    Assert.StartsWith("whsec_", newSecret);
    Assert.NotEqual(ControlledReceiver.SigningSecret, newSecret);
    Assert.DoesNotContain(newSecret, await client.GetStringAsync(path));
    Assert.DoesNotContain("encryptedSigningSecret", await client.GetStringAsync(path), StringComparison.OrdinalIgnoreCase);
    await AssertSignatures(newSecret, ControlledReceiver.SigningSecret);
    clock.Advance(TimeSpan.FromHours(1) - TimeSpan.FromSeconds(1));
    await AssertSignatures(newSecret, ControlledReceiver.SigningSecret);
    clock.Advance(TimeSpan.FromSeconds(1));
    await AssertSignatures(newSecret);

    var concurrent = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
    {
      var rotated = await client.PostAsJsonAsync($"{path}/rotate-signing-secret", new { overlapHours = 168 });
      Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
      return (await rotated.Content.ReadFromJsonAsync<RotateDestinationSigningSecretEndpoint.Response>())!.SigningSecret;
    }));
    await AssertSignatures(concurrent);
    var revoked = await client.PostAsJsonAsync($"{path}/rotate-signing-secret", new { });
    Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);
    var replacement = (await revoked.Content.ReadFromJsonAsync<RotateDestinationSigningSecretEndpoint.Response>())!;
    Assert.Null(replacement.PreviousSecretExpiresAt);
    await AssertSignatures(replacement.SigningSecret);
    Assert.Equal(HttpStatusCode.OK, (await client.DeleteAsync(path)).StatusCode);
    Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"{path}/rotate-signing-secret", new { overlapHours = 1 })).StatusCode);
  }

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
      Assert.Equal((await db.Deliveries.SingleAsync()).Id.ToString(), context.Request.Headers["webhook-id"]);
      Assert.StartsWith("v1,", context.Request.Headers["webhook-signature"].ToString());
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

  private async Task<EventFactory> CreateFactory(CommitGate? gate = null)
  {
    await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(postgreSql.ConnectionString).Options);
    await context.Database.EnsureDeletedAsync();
    await context.Database.MigrateAsync();
    return new(postgreSql.ConnectionString, gate);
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
    var secret = ControlledReceiver.SecretProtector.Protect(ControlledReceiver.SigningSecret);
    var destination = new Destination(project.Id, DestinationName.Create("Accounting").AsT0,
        DestinationUrl.Create("https://example.com/webhook").AsT0, secret.Ciphertext, secret.KeyVersion);
    context.Add(new User(organization.Id, FullName.Create("Fictional Owner").AsT0, Email.Create(email).AsT0,
        new PasswordHasher().Hash("secret123")));
    context.AddRange(source, destination, new Route(project.Id, source.Id, destination.Id));
    await context.SaveChangesAsync();
    return source;
  }

  private sealed class EventFactory(string connectionString, CommitGate? gate = null) : WebApplicationFactory<Program>
  {
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
      builder.UseEnvironment("Development");
      builder.UseSetting("ConnectionStrings:Delivr", connectionString);
      builder.ConfigureServices(services =>
      {
        if (gate is not null) services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(gate));
        services.AddSingleton<ISecretProtector>(ControlledReceiver.SecretProtector);
        services.RemoveAll<TimeProvider>();
        services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero)));
      });
    }
  }
}
