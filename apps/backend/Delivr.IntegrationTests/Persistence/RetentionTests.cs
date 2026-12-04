using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using Delivr.Infrastructure.Persistence;
using Delivr.Infrastructure.Persistence.Repositories;
using Delivr.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Delivr.IntegrationTests.Persistence;

[Collection(PostgreSqlTestGroup.Name)]
public sealed class RetentionTests(PostgreSqlFixture postgreSql)
{
  private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero));

  [Fact]
  public async Task ExpiryRemovesWholeEventHistoryIncludingRecentReplaysButKeepsConfigurationAndFreshEvents()
  {
    await using var db = Context();
    await db.Database.EnsureDeletedAsync();
    await db.Database.MigrateAsync();
    var organization = new Organization();
    db.Add(organization);
    await db.SaveChangesAsync();
    var project = new Project(organization.Id, ProjectName.Create("Retention").AsT0);
    await new ProjectRepository(db).TryCreate(project, CancellationToken.None);
    var source = new Source(project.Id, SourceName.Create("Source").AsT0, RoutingKey.Generate());
    var destination = new Destination(project.Id, DestinationName.Create("Receiver").AsT0,
        DestinationUrl.Create("https://example.com/events").AsT0, [9], "v1");
    var cutoff = _clock.GetUtcNow().AddDays(-30);
    var expired = new Event(source.Id, cutoff, [1, 2], "text/plain", [], "reusable-key");
    var fresh = new Event(source.Id, cutoff.AddMicroseconds(1), [3], "text/plain", [], null);
    var delivery = new Delivery(expired.Id, destination.Id, cutoff);
    delivery.Start(_clock, TimeSpan.FromMinutes(1));
    delivery.Complete(_clock, 204, null, new() { ["x-request-id"] = "sensitive-header" }, [4, 5], null, 0.5);
    var replay = delivery.Replay(_clock.GetUtcNow());
    replay.Start(_clock, TimeSpan.FromMinutes(1));
    db.AddRange(source, destination, expired, fresh, delivery, replay);
    await db.SaveChangesAsync();

    var repository = new EventRepository(db, _clock);
    Assert.Equal(1, await repository.DeleteExpired(CancellationToken.None));
    Assert.Null(await repository.Get(organization.Id, expired.Id, CancellationToken.None));
    Assert.NotNull(await repository.Get(organization.Id, fresh.Id, CancellationToken.None));
    Assert.Empty(await db.Attempts.AsNoTracking().ToListAsync());
    Assert.Empty(await db.Deliveries.AsNoTracking().ToListAsync());
    Assert.Single(await db.Organizations.ToListAsync());
    Assert.Single(await db.Sources.ToListAsync());
    Assert.Single(await db.Destinations.ToListAsync());
    Assert.Equal(0, await repository.DeleteExpired(CancellationToken.None));
    var accepted = await repository.Ingest(new(source.RoutingKey.Value, [6], "text/plain", [], "reusable-key"), CancellationToken.None);
    Assert.True(accepted.IsT0);
    Assert.False(accepted.AsT0.Duplicate);
  }

  [Fact]
  public async Task ReplicasSkipLockedFanOutAndDrainBoundedBatchesWithoutDoubleDeletion()
  {
    await using var db = Context();
    await db.Database.EnsureDeletedAsync();
    await db.Database.MigrateAsync();
    var organization = new Organization();
    db.Add(organization);
    await db.SaveChangesAsync();
    var project = new Project(organization.Id, ProjectName.Create("Batches").AsT0);
    await new ProjectRepository(db).TryCreate(project, CancellationToken.None);
    var source = new Source(project.Id, SourceName.Create("Source").AsT0, RoutingKey.Generate());
    var destination = new Destination(project.Id, DestinationName.Create("Receiver").AsT0,
        DestinationUrl.Create("https://example.com/events").AsT0, [9], "v1");
    var events = Enumerable.Range(0, 70).Select(_ => new Event(source.Id,
        _clock.GetUtcNow().AddDays(-31), [1], "text/plain", [], null)).OrderBy(value => value.Id).ToArray();
    db.AddRange(source, destination);
    db.AddRange(events);
    db.AddRange(events.Take(32).Select(value => new Delivery(value.Id, destination.Id, _clock.GetUtcNow())));
    await db.SaveChangesAsync();
    await using var locked = Context();
    await using var transaction = await locked.Database.BeginTransactionAsync();
    await locked.Database.ExecuteSqlInterpolatedAsync($"""SELECT "Id" FROM "Destinations" WHERE "Id" = {destination.Id} FOR UPDATE""");
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    var deleted = 0;
    for (var round = 0; round < 4; round++)
    {
      var batches = await Task.WhenAll(Enumerable.Range(0, 3).Select(async _ =>
      {
        await using var worker = Context();
        return await new EventRepository(worker, _clock).DeleteExpired(deadline.Token);
      }));
      Assert.All(batches, count => Assert.InRange(count, 0, 32));
      deleted += batches.Sum();
    }
    Assert.Equal(38, deleted);
    Assert.NotNull(await new EventRepository(db, _clock).Get(organization.Id, events[0].Id, deadline.Token));
    await transaction.RollbackAsync();
    Assert.Equal(32, await new EventRepository(db, _clock).DeleteExpired(deadline.Token));
    Assert.Empty(await new EventRepository(db, _clock).List(organization.Id, new(), deadline.Token));
  }

  private AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>()
      .UseNpgsql(postgreSql.ConnectionString).Options);

  [Fact]
  public async Task DemoReplicasDeleteExpiredOrganizationsInBoundedBatchesAndNeverUseThePrivatePolicy()
  {
    await using var db = Context();
    await db.Database.EnsureDeletedAsync();
    await db.Database.MigrateAsync();
    var sessions = new List<DemoSession>();
    for (var index = 0; index < 36; index++)
    {
      var organization = new Organization();
      db.Add(organization);
      await db.SaveChangesAsync();
      var project = new Project(organization.Id, ProjectName.Create("Demo retention").AsT0);
      await new ProjectRepository(db).TryCreate(project, CancellationToken.None);
      var source = new Source(project.Id, SourceName.Create("Source").AsT0, RoutingKey.Generate());
      var destination = new Destination(project.Id, DestinationName.Create("Simulator").AsT0,
          DestinationUrl.Create("https://example.com/events").AsT0, [9], "v1");
      var value = new Event(source.Id, _clock.GetUtcNow().AddDays(-31), [1], "text/plain", [], null);
      var delivery = new Delivery(value.Id, destination.Id, _clock.GetUtcNow());
      delivery.Start(_clock, TimeSpan.FromMinutes(1));
      delivery.Complete(_clock, 200, null, [], [2], null, 0.5);
      var session = new DemoSession { OrganizationId = organization.Id, ExpiresAt = _clock.GetUtcNow().AddMicroseconds(index == 35 ? 1 : 0) };
      sessions.Add(session);
      db.AddRange(source, destination, value, delivery, session);
      await db.SaveChangesAsync();
    }
    Assert.Equal(0, await new EventRepository(db, _clock).DeleteExpired(CancellationToken.None));
    await using var locked = Context();
    await using var transaction = await locked.Database.BeginTransactionAsync();
    await locked.Database.ExecuteSqlInterpolatedAsync($"""SELECT "Id" FROM "DemoSessions" WHERE "Id" = {sessions[0].Id} FOR UPDATE""");
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    var batches = await Task.WhenAll(Enumerable.Range(0, 3).Select(async _ =>
    {
      await using var worker = Context();
      return await new DemoRepository(worker, _clock).DeleteExpired(deadline.Token);
    }));
    Assert.All(batches, count => Assert.InRange(count, 0, 32));
    Assert.Equal(34, batches.Sum());
    await transaction.RollbackAsync();
    Assert.Equal(1, await new DemoRepository(db, _clock).DeleteExpired(deadline.Token));
    Assert.Equal(sessions[35].OrganizationId, (await db.Organizations.AsNoTracking().SingleAsync()).Id);
    Assert.Single(await db.Events.AsNoTracking().ToListAsync());
    Assert.Single(await db.Deliveries.AsNoTracking().ToListAsync());
    Assert.Single(await db.Attempts.AsNoTracking().ToListAsync());
  }
}
