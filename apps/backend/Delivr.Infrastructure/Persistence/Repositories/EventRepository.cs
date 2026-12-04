using Delivr.Application.Abstractions.Persistence;
using Delivr.Application.Features.Events;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OneOf;

namespace Delivr.Infrastructure.Persistence.Repositories;

public sealed class EventRepository(AppDbContext dbContext, TimeProvider timeProvider) : IEventRepository
{
  public async Task<OneOf<AcceptedEvent, SourceNotFound>> Ingest(IngestEventCommand command, CancellationToken cancellationToken)
  {
    var key = RoutingKey.Create(command.RoutingKey);
    if (!key.IsT0) return new SourceNotFound();
    var now = timeProvider.GetUtcNow();
    await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
    // Hold configuration stable until the Event and its complete fan-out have committed.
    var source = await dbContext.Sources.FromSql($"""
        SELECT s.* FROM "Sources" s JOIN "Projects" p ON p."Id" = s."ProjectId"
        WHERE s."IsEnabled" AND s."ArchivedAt" IS NULL AND p."ArchivedAt" IS NULL
          AND (s."RoutingKey" = {key.AsT0.Value}
            OR (s."PreviousRoutingKey" = {key.AsT0.Value} AND s."PreviousRoutingKeyExpiresAt" > {now}))
        FOR SHARE OF s, p
        """).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
    if (source is null) return new SourceNotFound();
    if (command.IdempotencyKey is not null)
    {
      var existing = await FindDuplicate(source.Id, command.IdempotencyKey, cancellationToken);
      if (existing.HasValue) return new AcceptedEvent(existing.Value, true);
    }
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
      return new AcceptedEvent(value.Id, false);
    }
    catch (DbUpdateException exception) when (exception.InnerException is PostgresException
    { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_Events_SourceId_IdempotencyKey" })
    {
      await transaction.RollbackAsync(cancellationToken);
      foreach (var delivery in value.Deliveries.ToArray()) dbContext.Entry(delivery).State = EntityState.Detached;
      dbContext.Entry(value).State = EntityState.Detached;
      var existing = await FindDuplicate(source.Id, command.IdempotencyKey!, cancellationToken);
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
