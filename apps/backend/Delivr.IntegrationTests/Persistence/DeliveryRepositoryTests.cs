using System.Data.Common;
using Delivr.Application;
using Delivr.Application.Abstractions.Outbound;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using Delivr.Infrastructure;
using Delivr.Infrastructure.Outbound;
using Delivr.Infrastructure.Persistence;
using Delivr.Infrastructure.Persistence.Repositories;
using Delivr.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Delivr.IntegrationTests.Persistence;

[Collection(PostgreSqlTestGroup.Name)]
public sealed class DeliveryRepositoryTests(PostgreSqlFixture postgreSql)
{
  private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));

  [Fact]
  public async Task RetentionFencesLateCompletionAndAReplayAlreadyWaitingOnTheDestination()
  {
    await Seed(1);
    _clock.Advance(TimeSpan.FromDays(31));
    await using var worker = Context();
    var started = (await Repository(worker).StartNext(CancellationToken.None))!;
    await using var read = Context();
    var organizationId = await read.Projects.Select(value => value.OrganizationId).SingleAsync();
    var gate = new ReadGate("FOR UPDATE OF d SKIP LOCKED");
    await using var cleaner = Context(gate);
    await using var replayDb = Context();
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    var cleanup = new EventRepository(cleaner, _clock).DeleteExpired(deadline.Token);
    Task<Delivery?>? replay = null;
    try
    {
      await gate.Entered.Task.WaitAsync(deadline.Token);
      replay = Repository(replayDb).Replay(organizationId, started.EventId, started.Id, deadline.Token);
      while (await read.Database.SqlQuery<int>($"""
          SELECT count(*)::int AS "Value" FROM pg_stat_activity
          WHERE datname = current_database() AND wait_event_type = 'Lock' AND query LIKE '%original%'
          """).SingleAsync(deadline.Token) == 0)
      {
        Assert.False(replay.IsCompleted);
        await Task.Delay(10, deadline.Token);
      }
    }
    finally { gate.Release.TrySetResult(); }
    Assert.Equal(1, await cleanup);
    Assert.Null(await replay!);
    Assert.False(await Repository(worker).Complete(started, new(204, null, [], [], null), deadline.Token));
    Assert.Null(await new EventRepository(read, _clock).Get(organizationId, started.EventId, deadline.Token));
  }

  [Theory]
  [InlineData(true, false)]
  [InlineData(false, false)]
  [InlineData(true, true)]
  [InlineData(false, true)]
  public async Task DeactivationAndFanOutSerializeInEitherOrder(bool ingestWins, bool archive)
  {
    await Seed(0);
    await using var setup = Context();
    var source = await setup.Sources.SingleAsync();
    var destination = await setup.Destinations.SingleAsync();
    var project = await setup.Projects.SingleAsync();
    setup.Add(new Route(project.Id, source.Id, destination.Id));
    await setup.SaveChangesAsync();
    var gate = new ReadGate(ingestWins ? "Destinations" : "FOR UPDATE OF d");
    await using var ingestDb = ingestWins ? Context(gate) : Context();
    await using var configDb = ingestWins ? Context() : Context(gate);
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    Task<Delivr.Application.Features.Events.AcceptedEvent>? ingestion = null;
    Task<Delivr.Application.Features.Events.AcceptedEvent> Ingest() => ingestion = Accept();
    Task<Destination?> Disable() => archive
        ? new DestinationRepository(configDb).Archive(project.OrganizationId, project.Id, destination.Id, _clock.GetUtcNow(), deadline.Token)
        : new DestinationRepository(configDb).SetEnabled(project.OrganizationId, project.Id, destination.Id, false, deadline.Token);
    Task first = ingestWins ? Ingest() : Disable();
    Task? second = null;
    try
    {
      await gate.Entered.Task.WaitAsync(deadline.Token);
      second = ingestWins ? Disable() : Ingest();
      while (await setup.Database.SqlQuery<int>($"""
          SELECT count(*)::int AS "Value" FROM pg_stat_activity
          WHERE datname = current_database() AND wait_event_type = 'Lock'
            AND query LIKE '%Destinations%'
          """).SingleAsync(deadline.Token) == 0)
      {
        Assert.False(second.IsCompleted, "Configuration and fan-out must wait for each other's transaction.");
        await Task.Delay(10, deadline.Token);
      }
    }
    finally { gate.Release.TrySetResult(); }
    await first;
    await second!;
    await using var read = Context();
    var accepted = await ingestion!;
    var history = await new EventRepository(read, _clock).Get(project.OrganizationId, accepted.EventId, deadline.Token);
    if (ingestWins) Assert.Equal("Paused", Assert.Single(history!.Deliveries).Status);
    else Assert.Empty(history!.Deliveries);
    Assert.Null(await Repository(read).StartNext(deadline.Token));

    async Task<Delivr.Application.Features.Events.AcceptedEvent> Accept() =>
        (await new EventRepository(ingestDb, _clock).Ingest(
            new(source.RoutingKey.Value, [65], "text/plain", [], null), deadline.Token)).AsT0;
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task DisableAndClaimSerializeWithoutCancellingAnAlreadyStartedAttempt(bool claimWins)
  {
    await Seed(1);
    var gate = new ReadGate(claimWins ? "LIMIT 1 FOR UPDATE OF p" : "FOR UPDATE OF d");
    await using var worker = claimWins ? Context(gate) : Context();
    await using var config = claimWins ? Context() : Context(gate);
    var project = await config.Projects.SingleAsync();
    var destinationId = await config.Destinations.Select(value => value.Id).SingleAsync();
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    Task<Destination?> Disable() => new DestinationRepository(config).SetEnabled(
        project.OrganizationId, project.Id, destinationId, false, deadline.Token);
    Task<Delivery?>? claim = null;
    Task<Destination?>? disable = null;
    if (claimWins) claim = Repository(worker).StartNext(deadline.Token);
    else disable = Disable();
    try
    {
      await gate.Entered.Task.WaitAsync(deadline.Token);
      if (claimWins) disable = Disable();
      else
      {
        claim = Repository(worker).StartNext(deadline.Token);
        Assert.Null(await claim);
      }
    }
    finally { gate.Release.TrySetResult(); }
    await disable!;
    var started = await claim!;
    if (claimWins)
    {
      Assert.NotNull(started);
      Assert.True(await Repository(worker).Complete(started, new(204, null, [], [], null), deadline.Token));
    }
    await using var read = Context();
    var history = await read.Deliveries.Include(value => value.Attempts).SingleAsync(deadline.Token);
    Assert.Equal(claimWins ? "Delivered" : "Paused", history.Status);
    Assert.Equal(claimWins ? 1 : 0, history.Attempts.Count);
    Assert.Null(await Repository(read).StartNext(deadline.Token));
  }

  [Theory]
  [InlineData(204, false, "Delivered", false)]
  [InlineData(400, false, "Failed", false)]
  [InlineData(503, false, "Paused", false)]
  [InlineData(null, true, "Paused", false)]
  [InlineData(503, false, "Paused", true)]
  [InlineData(null, true, "Paused", true)]
  public async Task InFlightAttemptFinishesOrExpiresWhileDisabledWithoutLosingHistory(
      int? statusCode, bool expired, string expectedStatus, bool disableAfterCompletion)
  {
    await Seed(1);
    await using var worker = Context();
    var repository = Repository(worker);
    var delivery = (await repository.StartNext(CancellationToken.None))!;
    var attemptId = Assert.Single(delivery.Attempts).Id;
    if (!disableAfterCompletion) await Disable();
    if (expired)
    {
      _clock.Advance(TimeSpan.FromMinutes(1));
      await using var recovery = Context();
      Assert.Null(await Repository(recovery).StartNext(CancellationToken.None));
    }
    else Assert.True(await repository.Complete(delivery, new(statusCode, null, [], [], "30"), CancellationToken.None));
    if (disableAfterCompletion) await Disable();

    await using var read = Context();
    var persisted = await read.Deliveries.Include(value => value.Attempts).SingleAsync();
    Assert.Equal(expectedStatus, persisted.Status);
    var attempt = Assert.Single(persisted.Attempts);
    Assert.Equal(attemptId, attempt.Id);
    Assert.Equal(expired ? "Abandoned" : "Response", attempt.Outcome);
    Assert.Null(persisted.LeaseToken);
    var nextAttemptAt = persisted.NextAttemptAt;
    if (expectedStatus == "Paused" && !expired)
      Assert.Equal(_clock.GetUtcNow().AddSeconds(30), nextAttemptAt);
    var projectToResume = await read.Projects.SingleAsync();
    await new DestinationRepository(read).SetEnabled(projectToResume.OrganizationId, projectToResume.Id,
        delivery.DestinationId, true, CancellationToken.None);
    await read.Entry(persisted).ReloadAsync();
    Assert.Equal(expectedStatus == "Paused" ? "Retrying" : expectedStatus, persisted.Status);
    Assert.Equal(nextAttemptAt, persisted.NextAttemptAt);
    if (expectedStatus == "Paused")
    {
      await using var next = Context();
      Assert.Null(await Repository(next).StartNext(CancellationToken.None));
      _clock.SetUtcNow(nextAttemptAt!.Value);
      var resumed = (await Repository(next).StartNext(CancellationToken.None))!;
      Assert.Equal(delivery.Id, resumed.Id);
      Assert.Equal(2, resumed.Attempts.Count);
      Assert.Contains(resumed.Attempts, value => value.Id == attemptId);
    }

    async Task Disable()
    {
      await using var config = Context();
      var project = await config.Projects.SingleAsync();
      await new DestinationRepository(config).SetEnabled(project.OrganizationId, project.Id,
          delivery.DestinationId, false, CancellationToken.None);
    }
  }

  [Fact]
  public async Task UpgradeKeepsPreviouslyAcceptedUnsafeDestinationsReadableAndDoesNotStarveOtherWork()
  {
    await Seed(2, 2);
    Guid blockedDestinationId;
    await using (var db = Context())
    {
      var migrator = db.GetService<IMigrator>();
      await migrator.MigrateAsync("20261203183128_AddDeliveryLeases");
      blockedDestinationId = await db.Destinations.OrderBy(value => value.Id).Select(value => value.Id).FirstAsync();
      // This public Azure platform address was accepted by the pre-#10 URL policy.
      await db.Database.ExecuteSqlInterpolatedAsync($"""
          UPDATE "Destinations" SET "Url" = 'https://168.63.129.16/webhook' WHERE "Id" = {blockedDestinationId}
          """);
      await migrator.MigrateAsync();
    }
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["ConnectionStrings:Delivr"] = postgreSql.ConnectionString
    }).Build();
    var collection = new ServiceCollection().AddLogging().AddApplication().AddInfrastructure(configuration);
    collection.AddSingleton<TimeProvider>(_clock);
    collection.AddSingleton<Delivr.Application.Abstractions.Security.ISecretProtector>(ControlledReceiver.SecretProtector);
    await using var services = collection.BuildServiceProvider();
    await using (var scope = services.CreateAsyncScope())
      Assert.True(await scope.ServiceProvider.GetRequiredService<Delivr.Application.Features.Deliveries.ProcessDeliveryHandler>()
          .Handle(CancellationToken.None));
    await using var read = Context();
    var blocked = await read.Deliveries.Include(value => value.Attempts).Include(value => value.Destination)
        .SingleAsync(value => value.DestinationId == blockedDestinationId);
    Assert.Equal("https://168.63.129.16/webhook", blocked.Destination.Url.Value);
    Assert.Equal("Retrying", blocked.Status);
    Assert.Equal("destination_blocked", Assert.Single(blocked.Attempts).Error);
    var next = await Repository(read).StartNext(CancellationToken.None);
    Assert.NotNull(next);
    Assert.NotEqual(blockedDestinationId, next.DestinationId);
  }

  [Fact]
  public async Task CapacityIsRecheckedWhenAnotherClaimCommitsAfterTheCandidateSnapshot()
  {
    await Seed(2);
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    await using var gate = Context();
    await gate.Database.OpenConnectionAsync(deadline.Token);
    await gate.Database.ExecuteSqlRawAsync("SELECT pg_advisory_lock(9009)", deadline.Token);
    await using var delayed = Context(new SnapshotGate());
    var claiming = Repository(delayed, 1).StartNext(deadline.Token);
    try
    {
      // PostgreSQL has taken this statement's snapshot before blocking on the advisory gate.
      while (await gate.Database.SqlQuery<int>($"""
          SELECT count(*)::int AS "Value" FROM pg_stat_activity
          WHERE wait_event = 'advisory' AND query LIKE '%claim_snapshot_gate%'
          """).SingleAsync(deadline.Token) == 0)
        await Task.Delay(10, deadline.Token);
      await using var winner = Context();
      Assert.NotNull(await Repository(winner, 1).StartNext(deadline.Token));
    }
    finally
    {
      await gate.Database.ExecuteSqlRawAsync("SELECT pg_advisory_unlock(9009)", CancellationToken.None);
    }
    Assert.Null(await claiming);
    Assert.Equal(1, await gate.Attempts.CountAsync(deadline.Token));
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task CompletionAndRecoveryCannotBothFinalizeTheSameAttempt(bool completionWins)
  {
    await Seed(1);
    var pause = new ReadGate(completionWins ? "AND \"LeaseToken\"" : "LIMIT 32 FOR UPDATE SKIP LOCKED");
    await using var completingDb = completionWins ? Context(pause) : Context();
    var completing = Repository(completingDb);
    var delivery = (await completing.StartNext(CancellationToken.None))!;
    _clock.Advance(TimeSpan.FromSeconds(completionWins ? 59 : 60));
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    await using var recoveringDb = completionWins ? Context() : Context(pause);
    var recovering = Repository(recoveringDb);
    var first = completionWins
        ? completing.Complete(delivery, new(204, null, [], [], null), deadline.Token)
        : Recover();
    try
    {
      await pause.Entered.Task.WaitAsync(deadline.Token);
      if (completionWins)
      {
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(await recovering.StartNext(deadline.Token));
        await using var during = Context();
        var inFlight = await during.Deliveries.Include(value => value.Attempts).SingleAsync(deadline.Token);
        Assert.Equal("Processing", inFlight.Status);
        Assert.Equal("Started", Assert.Single(inFlight.Attempts).Outcome);
      }
      else Assert.False(await completing.Complete(delivery, new(200, null, [], [], null), deadline.Token));
    }
    finally
    {
      pause.Release.TrySetResult();
    }
    Assert.True(await first);
    await using var read = Context();
    var persisted = await read.Deliveries.Include(value => value.Attempts).SingleAsync(deadline.Token);
    Assert.Equal(completionWins ? "Delivered" : "Retrying", persisted.Status);
    Assert.Equal(completionWins ? "Response" : "Abandoned", Assert.Single(persisted.Attempts).Outcome);

    async Task<bool> Recover()
    {
      Assert.Null(await recovering.StartNext(deadline.Token));
      return true;
    }
  }

  [Fact]
  public async Task ConcurrentRecoveryIncludesLegacyClaimsAndStopsAfterEightAbandonedAttempts()
  {
    await Seed(1);
    for (var number = 1; number <= 8; number++)
    {
      await using (var crashed = Context())
      {
        var delivery = await Repository(crashed).StartNext(CancellationToken.None);
        Assert.NotNull(delivery);
        Assert.Equal(number, delivery.Attempts.Count);
        if (number == 1)
        {
          // Simulate a #8 Processing row with an unfinished Attempt but no lease columns.
          var migrator = crashed.GetService<IMigrator>();
          await migrator.MigrateAsync("20261203171623_AddDeliveryAttempts");
          await migrator.MigrateAsync();
        }
        if (number == 8)
        {
          delivery.Destination.Archive(_clock.GetUtcNow());
          await crashed.SaveChangesAsync();
        }
      }
      _clock.Advance(TimeSpan.FromMinutes(1));
      var recovered = await Task.WhenAll(Enumerable.Range(0, 12).Select(async _ =>
      {
        await using var db = Context();
        return await Repository(db).StartNext(CancellationToken.None);
      }));
      Assert.All(recovered, Assert.Null);
      await using var read = Context();
      var persisted = await read.Deliveries.Include(value => value.Attempts).SingleAsync();
      Assert.Equal(number, persisted.Attempts.Count);
      Assert.All(persisted.Attempts, attempt =>
      {
        Assert.Equal("Abandoned", attempt.Outcome);
        Assert.NotNull(attempt.FinishedAt);
      });
      Assert.Null(persisted.LeaseToken);
      if (number == 8)
      {
        Assert.Equal("Failed", persisted.Status);
        Assert.Null(persisted.NextAttemptAt);
      }
      else
      {
        Assert.Equal("Retrying", persisted.Status);
        _clock.SetUtcNow(persisted.NextAttemptAt!.Value);
      }
    }
  }

  [Fact]
  public async Task LockedDeliveriesAreSkippedWithoutBlockingOtherWork()
  {
    await Seed(3);
    await using var locked = Context();
    await using var transaction = await locked.Database.BeginTransactionAsync();
    var first = (await locked.Deliveries.FromSqlRaw("""
        SELECT * FROM "Deliveries" ORDER BY "Id" LIMIT 1 FOR UPDATE
        """).ToListAsync()).Single();
    await using var worker = Context();
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(3));
    var claimed = await Repository(worker).StartNext(deadline.Token);
    Assert.NotNull(claimed);
    Assert.NotEqual(first.Id, claimed.Id);
    Assert.Equal("Pending", (await locked.Entry(first).GetDatabaseValuesAsync())!["Status"]);
  }

  [Fact]
  public async Task WorkerBoundsActualHttpConcurrencyAndHoldsNoTransactionDuringIo()
  {
    await Seed(12, 3);
    var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var active = 0;
    var received = 0;
    var peak = 0;
    var gate = new object();
    await using var receiver = await ControlledReceiver.Start(async context =>
    {
      lock (gate)
      {
        active++;
        received++;
        peak = Math.Max(peak, active);
        if (received == 3) entered.TrySetResult();
      }
      await release.Task.WaitAsync(context.RequestAborted);
      context.Response.StatusCode = 204;
      lock (gate) active--;
    });
    await using (var db = Context())
    {
      foreach (var destination in await db.Destinations.ToListAsync())
        destination.Update(destination.Name, DestinationUrl.Create(receiver.Url).AsT0);
      await db.SaveChangesAsync();
    }
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["ConnectionStrings:Delivr"] = postgreSql.ConnectionString,
      ["Delivery:Enabled"] = "true",
      ["Delivery:MaxConcurrency"] = "3"
    }).Build();
    var collection = new ServiceCollection().AddLogging().AddApplication().AddInfrastructure(configuration).AddWorkers(configuration);
    collection.AddSingleton<Delivr.Application.Abstractions.Security.ISecretProtector>(ControlledReceiver.SecretProtector);
    collection.AddHttpClient<IOutboundDelivery, HttpOutboundDelivery>().ConfigurePrimaryHttpMessageHandler(receiver.Connect);
    await using var services = collection.BuildServiceProvider();
    var worker = services.GetServices<IHostedService>().OfType<DeliveryWorker>().Single();
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
    await worker.StartAsync(deadline.Token);
    try
    {
      await entered.Task.WaitAsync(deadline.Token);
      await using var read = Context();
      Assert.Equal(3, await read.Deliveries.CountAsync(value => value.Status == "Processing", deadline.Token));
      Assert.Equal(0, await read.Database.SqlQuery<int>($"""
          SELECT count(*)::int AS "Value" FROM pg_stat_activity
          WHERE datname = current_database() AND state = 'idle in transaction'
          """).SingleAsync(deadline.Token));
      // Acquiring every in-flight Delivery lock would fail if a claim transaction spanned HTTP.
      await using (var transaction = await read.Database.BeginTransactionAsync(deadline.Token))
      {
        var unlocked = await read.Deliveries.FromSqlRaw("""
            SELECT * FROM "Deliveries" WHERE "Status" = 'Processing' FOR UPDATE NOWAIT
            """).ToListAsync(deadline.Token);
        Assert.Equal(3, unlocked.Count);
        await transaction.CommitAsync(deadline.Token);
      }
      release.TrySetResult();
      while (await read.Deliveries.CountAsync(value => value.Status == "Delivered", deadline.Token) < 12)
        await Task.Delay(20, deadline.Token);
      Assert.Equal(3, peak);
      Assert.Equal(12, received);
      Assert.Equal(12, await read.Attempts.CountAsync(value => value.StatusCode == 204, deadline.Token));
    }
    finally
    {
      release.TrySetResult();
      await worker.StopAsync(CancellationToken.None);
    }
  }

  [Theory]
  [InlineData(1)]
  [InlineData(3)]
  public async Task DestinationLimitIsSharedAcrossWorkersAndDoesNotStarveOtherDestinations(int limit)
  {
    await Seed(24, 3);
    var claimed = new List<Delivery>();
    // Separate contexts represent replicas; repeat polling after transient SKIP LOCKED misses.
    for (var round = 0; round < 8; round++)
    {
      var batch = await Task.WhenAll(Enumerable.Range(0, 12).Select(async _ =>
      {
        await using var db = Context();
        return await Repository(db, limit).StartNext(CancellationToken.None);
      }));
      claimed.AddRange(batch.OfType<Delivery>());
    }
    Assert.Equal(3 * limit, claimed.Count);
    Assert.Equal(3, claimed.Select(value => value.DestinationId).Distinct().Count());
    Assert.All(claimed.GroupBy(value => value.DestinationId), group => Assert.Equal(limit, group.Count()));
    await using var completedDb = Context();
    Assert.True(await Repository(completedDb).Complete(
        claimed[0], new(204, null, [], [], null), CancellationToken.None));
    await using var replacementDb = Context();
    var replacement = await Repository(replacementDb, limit).StartNext(CancellationToken.None);
    Assert.NotNull(replacement);
    Assert.Equal(claimed[0].DestinationId, replacement.DestinationId);
    Assert.DoesNotContain(replacement.Id, claimed.Select(value => value.Id));
  }

  [Fact]
  public async Task CrashRecoveryPreservesAbandonmentAndFencesLateResults()
  {
    await Seed(1);
    await using var crashedDb = Context();
    var crashed = Repository(crashedDb);
    var old = (await crashed.StartNext(CancellationToken.None))!;
    var oldToken = old.LeaseToken;
    _clock.Advance(TimeSpan.FromMinutes(1));
    Assert.False(await crashed.Complete(old, new(200, null, [], [65], null), CancellationToken.None));
    await using var recoveredDb = Context();
    var recovered = Repository(recoveredDb);
    Assert.Null(await recovered.StartNext(CancellationToken.None));
    await using (var read = Context())
    {
      var delivery = await read.Deliveries.Include(value => value.Attempts).SingleAsync();
      Assert.Equal("Retrying", delivery.Status);
      Assert.InRange(delivery.NextAttemptAt!.Value, _clock.GetUtcNow().AddSeconds(4), _clock.GetUtcNow().AddSeconds(6));
      Assert.Equal("Abandoned", Assert.Single(delivery.Attempts).Outcome);
    }
    _clock.Advance(TimeSpan.FromSeconds(6));
    // A fresh worker after recovery, not the crashed scope, acquires the next lease.
    await using var nextDb = Context();
    var next = Repository(nextDb);
    var current = (await next.StartNext(CancellationToken.None))!;
    Assert.NotEqual(oldToken, current.LeaseToken);
    Assert.False(await crashed.Complete(old, new(400, null, [], [66], null), CancellationToken.None));
    Assert.True(await next.Complete(current, new(204, null, [], [], null), CancellationToken.None));
    Assert.False(await crashed.Complete(old, new(200, null, [], [65], null), CancellationToken.None));
    await using var final = Context();
    var completed = await final.Deliveries.Include(value => value.Attempts).SingleAsync();
    Assert.Equal("Delivered", completed.Status);
    Assert.Equal(new[] { "Abandoned", "Response" }, completed.Attempts.OrderBy(value => value.Number).Select(value => value.Outcome));
    Assert.Equal(204, completed.Attempts.Single(value => value.Number == 2).StatusCode);
    Assert.Null(completed.LeaseToken);
  }

  [Fact]
  public async Task ConcurrentClaimersNeverStartTheSameDeliveryTwice()
  {
    await Seed(24);
    var claims = await Task.WhenAll(Enumerable.Range(0, 12).Select(async _ =>
    {
      await using var db = Context();
      return await Repository(db).StartNext(CancellationToken.None);
    }));
    var claimed = claims.OfType<Delivery>().ToArray();
    Assert.NotEmpty(claimed);
    Assert.Equal(claimed.Length, claimed.Select(value => value.Id).Distinct().Count());
    await using var read = Context();
    Assert.Equal(claimed.Length, await read.Attempts.CountAsync());
    Assert.All(claimed, delivery => Assert.Equal("Started", Assert.Single(delivery.Attempts).Outcome));
  }

  private DeliveryRepository Repository(AppDbContext db, int destinationLimit = 2) =>
      new(db, _clock, Options.Create(new DeliveryOptions { MaxConcurrencyPerDestination = destinationLimit }));

  private AppDbContext Context(DbCommandInterceptor? interceptor = null)
  {
    var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(postgreSql.ConnectionString);
    if (interceptor is not null) options.AddInterceptors(interceptor);
    return new(options.Options);
  }

  // These gates only arrange real PostgreSQL interleavings; assertions use repository results/history.
  private sealed class SnapshotGate : DbCommandInterceptor
  {
    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
      command.CommandText = command.CommandText.Replace("SELECT p.* FROM \"Destinations\" p", """
          WITH claim_snapshot_gate AS MATERIALIZED (SELECT pg_advisory_xact_lock(9009))
          SELECT p.* FROM "Destinations" p CROSS JOIN claim_snapshot_gate
          """, StringComparison.Ordinal);
      return ValueTask.FromResult(result);
    }
  }

  private sealed class ReadGate(string statement) : DbCommandInterceptor
  {
    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public override async ValueTask<InterceptionResult> DataReaderClosingAsync(DbCommand command,
        DataReaderClosingEventData eventData, InterceptionResult result)
    {
      if (command.CommandText.Contains(statement, StringComparison.Ordinal))
      {
        // Finish the statement first, so an implicit transaction cannot masquerade as
        // a transaction spanning the ownership check and the subsequent writes.
        await eventData.DataReader.CloseAsync();
        Entered.TrySetResult();
        await Release.Task.WaitAsync(TimeSpan.FromSeconds(10));
      }
      return result;
    }
  }

  private async Task Seed(int deliveries, int destinations = 1)
  {
    await using var db = Context();
    await db.Database.EnsureDeletedAsync();
    await db.Database.MigrateAsync();
    var organization = new Organization();
    db.Add(organization);
    await db.SaveChangesAsync();
    var project = new Project(organization.Id, ProjectName.Create("Queue tests").AsT0);
    Assert.True(await new ProjectRepository(db).TryCreate(project, CancellationToken.None));
    var source = new Source(project.Id, SourceName.Create("Invoices").AsT0, RoutingKey.Generate());
    var secret = ControlledReceiver.SecretProtector.Protect(ControlledReceiver.SigningSecret);
    var receivers = Enumerable.Range(0, destinations).Select(index => new Destination(project.Id,
        DestinationName.Create($"Receiver {index}").AsT0, DestinationUrl.Create("https://example.com/events").AsT0,
        secret.Ciphertext, secret.KeyVersion)).ToArray();
    var message = new Event(source.Id, _clock.GetUtcNow(), [65], "text/plain", [], null);
    db.AddRange(source, message);
    db.AddRange(receivers);
    for (var index = 0; index < deliveries; index++)
      db.Add(new Delivery(message.Id, receivers[index % destinations].Id, _clock.GetUtcNow()));
    await db.SaveChangesAsync();
  }
}
