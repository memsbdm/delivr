using Delivr.Application.Abstractions.Persistence;
using Delivr.Application.Features.Demo;
using Delivr.Application.Features.Events;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using Delivr.Infrastructure.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using OneOf;

namespace Delivr.Infrastructure.Persistence.Repositories;

public sealed class EventRepository(AppDbContext dbContext, TimeProvider timeProvider,
    IOptionsMonitor<DemoOptions>? demoOptions = null) : IEventRepository
{
  public async Task<int> DeleteExpired(CancellationToken cancellationToken)
  {
    var cutoff = timeProvider.GetUtcNow().AddDays(-30);
    var afterTime = DateTimeOffset.MinValue;
    var afterId = Guid.Empty;
    while (true)
    {
      await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
      // Keyset pagination lets a fully locked prefix yield to independent Events.
      // Each transaction still examines at most 32 roots and never loads bodies.
      var page = await dbContext.Database.SqlQuery<RetentionCandidate>($"""
          SELECT e."Id", e."ReceivedAt" FROM "Events" e
          JOIN "Sources" s ON s."Id" = e."SourceId"
          JOIN "Projects" p ON p."Id" = s."ProjectId"
          WHERE e."ReceivedAt" <= {cutoff} AND (e."ReceivedAt", e."Id") > ({afterTime}, {afterId})
            AND NOT EXISTS (SELECT 1 FROM "DemoSessions" demo WHERE demo."OrganizationId" = p."OrganizationId")
          ORDER BY e."ReceivedAt", e."Id" LIMIT 32
          """).ToArrayAsync(cancellationToken);
      if (page.Length == 0) return 0;
      afterTime = page[^1].ReceivedAt;
      afterId = page[^1].Id;
      var candidates = page.Select(value => value.Id).ToArray();
      // Preserve Destination-before-Event/Delivery ordering without waiting on busy receivers.
      var destinations = await dbContext.Database.SqlQuery<Guid>($"""
          SELECT d."Id" AS "Value" FROM "Destinations" d
          WHERE EXISTS (SELECT 1 FROM "Deliveries" work WHERE work."DestinationId" = d."Id" AND work."EventId" = ANY({candidates}))
          ORDER BY d."Id" FOR UPDATE OF d SKIP LOCKED
          """).ToArrayAsync(cancellationToken);
      var ids = await dbContext.Database.SqlQuery<Guid>($"""
          SELECT e."Id" AS "Value" FROM "Events" e
          WHERE e."Id" = ANY({candidates})
            AND NOT EXISTS (SELECT 1 FROM "Deliveries" work WHERE work."EventId" = e."Id"
              AND NOT (work."DestinationId" = ANY({destinations})))
          ORDER BY e."Id" FOR UPDATE OF e SKIP LOCKED
          """).ToArrayAsync(cancellationToken);
      // Notify while the ownership path still exists; PostgreSQL publishes only after commit.
      foreach (var id in ids) await HistoryNotifications.EventChanged(dbContext, id, cancellationToken);
      var deleted = await dbContext.Events.Where(value => ids.Contains(value.Id)).ExecuteDeleteAsync(cancellationToken);
      await transaction.CommitAsync(cancellationToken);
      if (deleted > 0) return deleted;
    }
  }

  private sealed record RetentionCandidate(Guid Id, DateTimeOffset ReceivedAt);

  public async Task<EventStatistics> GetStatistics(Guid organizationId, StatisticsFilter filter, CancellationToken cancellationToken)
  {
    // One statement gives all metrics the same MVCC snapshot, without loading retained bodies or Attempts.
    var row = await dbContext.Database.SqlQuery<StatisticsRow>($"""
        WITH events AS MATERIALIZED (
          SELECT e."Id" FROM "Events" e
          JOIN "Sources" s ON s."Id" = e."SourceId"
          JOIN "Projects" p ON p."Id" = s."ProjectId"
          WHERE p."OrganizationId" = {organizationId}
            AND ({filter.ProjectId}::uuid IS NULL OR p."Id" = {filter.ProjectId})
            AND ({filter.SourceId}::uuid IS NULL OR s."Id" = {filter.SourceId})
            AND ({filter.From.HasValue} = false OR e."ReceivedAt" >= {filter.From.GetValueOrDefault().ToUniversalTime()})
            AND ({filter.Until.HasValue} = false OR e."ReceivedAt" < {filter.Until.GetValueOrDefault().ToUniversalTime()})
        ), deliveries AS MATERIALIZED (
          SELECT d."Id", d."EventId", d."Status" FROM "Deliveries" d
          JOIN events e ON e."Id" = d."EventId"
          WHERE ({filter.DestinationId}::uuid IS NULL OR d."DestinationId" = {filter.DestinationId})
            AND ({filter.Status}::text IS NULL OR d."Status" = {filter.Status})
        ), attempts AS (
          SELECT a."DurationMs" FROM "Attempts" a JOIN deliveries d ON d."Id" = a."DeliveryId"
        )
        SELECT
          (SELECT count(*) FROM events e WHERE
            ({filter.DestinationId}::uuid IS NULL AND {filter.Status}::text IS NULL)
            OR EXISTS (SELECT 1 FROM deliveries d WHERE d."EventId" = e."Id")) AS "EventCount",
          count(*) AS "DeliveryCount",
          (SELECT count(*) FROM attempts) AS "AttemptCount",
          count(*) FILTER (WHERE "Status" IN ('Pending', 'Retrying')) AS "QueueDepth",
          count(*) FILTER (WHERE "Status" = 'Delivered')::float8 /
            NULLIF(count(*) FILTER (WHERE "Status" IN ('Delivered', 'Failed')), 0) AS "SuccessRate",
          (SELECT percentile_cont(0.5) WITHIN GROUP (ORDER BY "DurationMs") FROM attempts) AS "LatencyP50Ms",
          (SELECT percentile_cont(0.95) WITHIN GROUP (ORDER BY "DurationMs") FROM attempts) AS "LatencyP95Ms",
          ARRAY[count(*) FILTER (WHERE "Status" = 'Pending'), count(*) FILTER (WHERE "Status" = 'Processing'),
            count(*) FILTER (WHERE "Status" = 'Retrying'), count(*) FILTER (WHERE "Status" = 'Paused'),
            count(*) FILTER (WHERE "Status" = 'Delivered'), count(*) FILTER (WHERE "Status" = 'Failed')] AS "StatusCounts"
        FROM deliveries
        """).SingleAsync(cancellationToken);
    string[] statuses = ["Pending", "Processing", "Retrying", "Paused", "Delivered", "Failed"];
    return new(row.EventCount, row.DeliveryCount, row.AttemptCount, row.QueueDepth, row.SuccessRate,
        row.LatencyP50Ms, row.LatencyP95Ms, statuses.Select((status, index) => new StatusCount(status, row.StatusCounts[index])).ToArray());
  }

  private sealed record StatisticsRow(long EventCount, long DeliveryCount, long AttemptCount, long QueueDepth,
      double? SuccessRate, double? LatencyP50Ms, double? LatencyP95Ms, long[] StatusCounts);

  public async Task<OneOf<AcceptedEvent, SourceNotFound, DemoRateLimited>> Ingest(IngestEventCommand command, CancellationToken cancellationToken)
  {
    using var activity = OperationalTelemetry.Start("event.ingest");
    var key = RoutingKey.Create(command.RoutingKey);
    if (!key.IsT0) return new SourceNotFound();
    var now = timeProvider.GetUtcNow();
    await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
    // Serialize quota decisions with ingestion, reset, and expiry across all API replicas.
    var demo = await dbContext.DemoSessions.FromSql($"""
        SELECT demo.* FROM "DemoSessions" demo
        JOIN "Projects" p ON p."OrganizationId" = demo."OrganizationId"
        JOIN "Sources" s ON s."ProjectId" = p."Id"
        WHERE s."RoutingKey" = {key.AsT0.Value} OR s."PreviousRoutingKey" = {key.AsT0.Value}
        FOR UPDATE OF demo
        """).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
    if (demo is not null && (demoOptions?.CurrentValue.Enabled != true || demo.ExpiresAt <= now)) return new SourceNotFound();
    // Hold configuration stable until the Event and its complete fan-out have committed.
    var source = await dbContext.Sources.FromSql($"""
        SELECT s.* FROM "Sources" s JOIN "Projects" p ON p."Id" = s."ProjectId"
        WHERE s."IsEnabled" AND s."ArchivedAt" IS NULL AND p."ArchivedAt" IS NULL
          AND (s."RoutingKey" = {key.AsT0.Value}
            OR (s."PreviousRoutingKey" = {key.AsT0.Value} AND s."PreviousRoutingKeyExpiresAt" > {now}))
        FOR SHARE OF s, p
        """).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
    if (source is null) return new SourceNotFound();
    if (demo is not null &&
        (!await DemoRepository.TakeRate(dbContext, "session:" + demo.Id, now, TimeSpan.FromMinutes(1), 10, cancellationToken)
         || !await DemoRepository.TakeRate(dbContext, "ingress:" + DemoRepository.AddressKey(command.ClientAddress), now, TimeSpan.FromMinutes(1), 30, cancellationToken)))
      return new DemoRateLimited();
    if (command.IdempotencyKey is not null)
    {
      var existing = await FindDuplicate(source.Id, command.IdempotencyKey, cancellationToken);
      if (existing.HasValue)
      {
        await transaction.CommitAsync(cancellationToken);
        activity?.SetTag("event.id", existing.Value);
        activity?.SetTag("event.duplicate", true);
        return new AcceptedEvent(existing.Value, true);
      }
    }
    if (demo is not null && await dbContext.Events.CountAsync(value => value.SourceId == source.Id, cancellationToken) >= 100)
      return new DemoRateLimited();
    var destinations = await dbContext.Destinations.FromSqlInterpolated($"""
        SELECT d.* FROM "Destinations" d
        WHERE d."IsEnabled" AND d."ArchivedAt" IS NULL
          AND EXISTS (SELECT 1 FROM "Routes" r WHERE r."SourceId" = {source.Id} AND r."DestinationId" = d."Id")
        ORDER BY d."Id" FOR SHARE OF d
        """).AsNoTracking().ToListAsync(cancellationToken);
    var value = new Event(source.Id, now, command.Body, command.ContentType, command.Headers, command.IdempotencyKey);
    value.Deliveries.AddRange(destinations.Select(destination => new Delivery(value.Id, destination.Id, now)));
    dbContext.Events.Add(value);
    try
    {
      await dbContext.SaveChangesAsync(cancellationToken);
      await HistoryNotifications.EventChanged(dbContext, value.Id, cancellationToken);
      await transaction.CommitAsync(cancellationToken);
      activity?.SetTag("event.id", value.Id);
      activity?.SetTag("event.duplicate", false);
      return new AcceptedEvent(value.Id, false);
    }
    catch (DbUpdateException exception) when (exception.InnerException is PostgresException
    { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_Events_SourceId_IdempotencyKey" })
    {
      await transaction.RollbackAsync(cancellationToken);
      foreach (var delivery in value.Deliveries.ToArray()) dbContext.Entry(delivery).State = EntityState.Detached;
      dbContext.Entry(value).State = EntityState.Detached;
      var existing = await FindDuplicate(source.Id, command.IdempotencyKey!, cancellationToken);
      activity?.SetTag("event.id", existing);
      activity?.SetTag("event.duplicate", true);
      return new AcceptedEvent(existing!.Value, true);
    }
  }

  private Task<Guid?> FindDuplicate(Guid sourceId, string key, CancellationToken cancellationToken) =>
      dbContext.Events.Where(value => value.SourceId == sourceId && value.IdempotencyKey == key)
          .Select(value => (Guid?)value.Id).SingleOrDefaultAsync(cancellationToken);

  public async Task<IReadOnlyList<EventSummary>> List(Guid organizationId, HistoryFilter filter, CancellationToken cancellationToken)
  {
    var query = dbContext.Events.AsNoTracking().Where(value => value.Source.Project.OrganizationId == organizationId);
    if (filter.ProjectId.HasValue) query = query.Where(value => value.Source.ProjectId == filter.ProjectId);
    if (filter.SourceId.HasValue) query = query.Where(value => value.SourceId == filter.SourceId);
    if (filter.From.HasValue) query = query.Where(value => value.ReceivedAt >= filter.From.Value.ToUniversalTime());
    if (filter.Until.HasValue) query = query.Where(value => value.ReceivedAt < filter.Until.Value.ToUniversalTime());
    if (filter.DestinationId.HasValue || filter.Status is not null)
      query = query.Where(value => value.Deliveries.Any(delivery =>
          (!filter.DestinationId.HasValue || delivery.DestinationId == filter.DestinationId)
          && (filter.Status == null || delivery.Status == filter.Status)));
    if (filter.BeforeTime.HasValue)
      query = query.Where(value => value.ReceivedAt < filter.BeforeTime
          || (value.ReceivedAt == filter.BeforeTime && value.Id.CompareTo(filter.BeforeId!.Value) < 0));
    return await query.OrderByDescending(value => value.ReceivedAt).ThenByDescending(value => value.Id)
        .Select(value => new EventSummary(value.Id, value.Source.ProjectId, value.SourceId, value.Source.Name.Value,
            value.ReceivedAt, value.ContentType, value.Deliveries.Count))
        .Take(filter.Limit + 1).ToListAsync(cancellationToken);
  }

  public async Task<EventDetail?> Get(Guid organizationId, Guid eventId, CancellationToken cancellationToken)
  {
    var value = await dbContext.Events.AsNoTracking().Include(value => value.Source)
        .Include(value => value.Deliveries).ThenInclude(delivery => delivery.Destination)
        .Include(value => value.Deliveries).ThenInclude(delivery => delivery.Attempts)
        .SingleOrDefaultAsync(value => value.Id == eventId && value.Source.Project.OrganizationId == organizationId, cancellationToken);
    return value is null ? null : new EventDetail(value, value.Source.Name.Value, value.Source.ProjectId,
        value.Deliveries.OrderBy(delivery => delivery.Id).Select(delivery => new DeliverySummary(delivery.Id,
            delivery.DestinationId, delivery.Destination.Name.Value, delivery.Status, delivery.CreatedAt,
            delivery.NextAttemptAt, delivery.Attempts.OrderBy(attempt => attempt.Number).Select(attempt =>
                new AttemptSummary(attempt.Id, attempt.Number, attempt.StartedAt, attempt.FinishedAt,
                    attempt.DurationMs, attempt.StatusCode, attempt.Outcome, attempt.Error, attempt.ResponseHeaders,
                    Convert.ToBase64String(attempt.ResponseExcerpt))).ToArray(), delivery.ReplayedFromDeliveryId)).ToArray());
  }
}
