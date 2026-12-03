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
    var collection = new ServiceCollection().AddLogging().AddApplication().AddInfrastructure(configuration);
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

  private AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>()
      .UseNpgsql(postgreSql.ConnectionString).Options);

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
    var receivers = Enumerable.Range(0, destinations).Select(index => new Destination(project.Id,
        DestinationName.Create($"Receiver {index}").AsT0, DestinationUrl.Create("https://example.com/events").AsT0,
        [1], "v1")).ToArray();
    var message = new Event(source.Id, _clock.GetUtcNow(), [65], "text/plain", [], null);
    db.AddRange(source, message);
    db.AddRange(receivers);
    for (var index = 0; index < deliveries; index++)
      db.Add(new Delivery(message.Id, receivers[index % destinations].Id, _clock.GetUtcNow()));
    await db.SaveChangesAsync();
  }
}
