using Delivr.Application.Abstractions.Outbound;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using Delivr.Infrastructure.Observability;
using Delivr.Infrastructure.Outbound;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Delivr.Infrastructure.Persistence.Repositories;

public sealed class DeliveryRepository(AppDbContext db, TimeProvider clock, IOptions<DeliveryOptions> options) : IDeliveryRepository
{
  public async Task<Delivery?> Replay(Guid organizationId, Guid eventId, Guid deliveryId, CancellationToken cancellationToken)
  {
    await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
    // Serialize with Destination lifecycle changes so Replay cannot bypass an operational pause.
    var destinations = await db.Destinations.FromSqlInterpolated($"""
        SELECT d.* FROM "Destinations" d
        JOIN "Deliveries" original ON original."DestinationId" = d."Id"
        JOIN "Events" e ON e."Id" = original."EventId"
        JOIN "Sources" s ON s."Id" = e."SourceId"
        JOIN "Projects" p ON p."Id" = s."ProjectId"
        WHERE original."Id" = {deliveryId} AND e."Id" = {eventId}
          AND p."OrganizationId" = {organizationId}
        FOR UPDATE OF d
        """).AsNoTracking().ToListAsync(cancellationToken);
    var destination = destinations.SingleOrDefault();
    if (destination is null) return null;
    // Retention may have deleted the history while this statement waited on the Destination.
    var original = await db.Deliveries.AsNoTracking().SingleOrDefaultAsync(value => value.Id == deliveryId, cancellationToken);
    if (original is null) return null;
    var replay = original.Replay(clock.GetUtcNow());
    if (!destination.IsEnabled || destination.IsArchived) replay.Pause();
    db.Deliveries.Add(replay);
    await db.SaveChangesAsync(cancellationToken);
    await HistoryNotifications.EventChanged(db, eventId, cancellationToken);
    await transaction.CommitAsync(cancellationToken);
    return replay;
  }

  public async Task<Delivery?> StartNext(CancellationToken cancellationToken)
  {
    using var activity = OperationalTelemetry.Start("delivery.claim");
    await RecoverExpired(cancellationToken);
    var now = clock.GetUtcNow();
    await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
    var limit = options.Value.MaxConcurrencyPerDestination;
    // Destination row locks serialize only short claims for that receiver, never HTTP calls.
    var destinations = await db.Destinations.FromSqlInterpolated($"""
        SELECT p.* FROM "Destinations" p
        WHERE p."IsEnabled" AND p."ArchivedAt" IS NULL
          AND EXISTS (SELECT 1 FROM "Deliveries" d WHERE d."DestinationId" = p."Id"
            AND d."Status" IN ('Pending', 'Retrying') AND d."NextAttemptAt" <= {now})
          AND (SELECT count(*) FROM "Deliveries" d WHERE d."DestinationId" = p."Id"
            AND d."Status" = 'Processing' AND d."LeaseExpiresAt" > {now}) < {limit}
        ORDER BY p."Id"
        LIMIT 1 FOR UPDATE OF p SKIP LOCKED
        """).ToListAsync(cancellationToken);
    var destination = destinations.SingleOrDefault();
    if (destination is null) return null;
    // Use a fresh READ COMMITTED snapshot after taking the lock: a competing claim may
    // have committed between the candidate scan and acquiring the Destination lock.
    if (await db.Deliveries.CountAsync(value => value.DestinationId == destination.Id
        && value.Status == "Processing" && value.LeaseExpiresAt > now, cancellationToken) >= limit) return null;
    var selected = await db.Deliveries.FromSqlInterpolated($"""
        SELECT d.* FROM "Deliveries" d
        WHERE d."DestinationId" = {destination.Id}
          AND d."Status" IN ('Pending', 'Retrying') AND d."NextAttemptAt" <= {now}
        ORDER BY d."NextAttemptAt", d."Id"
        LIMIT 1 FOR UPDATE OF d SKIP LOCKED
        """).ToListAsync(cancellationToken);
    var delivery = selected.SingleOrDefault();
    if (delivery is null) return null;
    await db.Entry(delivery).Reference(value => value.Event).LoadAsync(cancellationToken);
    await db.Entry(delivery).Reference(value => value.Destination).LoadAsync(cancellationToken);
    await db.Entry(delivery).Collection(value => value.Attempts).LoadAsync(cancellationToken);
    db.Attempts.Add(delivery.Start(clock, options.Value.LeaseDuration));
    await db.SaveChangesAsync(cancellationToken);
    await HistoryNotifications.EventChanged(db, delivery.EventId, cancellationToken);
    await transaction.CommitAsync(cancellationToken);
    activity?.SetTag("event.id", delivery.EventId);
    activity?.SetTag("delivery.id", delivery.Id);
    activity?.SetTag("destination.id", delivery.DestinationId);
    activity?.SetTag("attempt.number", delivery.Attempts.Count);
    return delivery;
  }

  public async Task<bool> Complete(Delivery delivery, DeliveryResponse response, CancellationToken cancellationToken)
  {
    using var activity = OperationalTelemetry.Start("delivery.complete");
    activity?.SetTag("delivery.id", delivery.Id);
    activity?.SetTag("event.id", delivery.EventId);
    activity?.SetTag("delivery.committed", false);
    if (delivery.LeaseToken is not { } token || delivery.LeaseExpiresAt <= clock.GetUtcNow()) return false;
    await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
    // Use the same Destination -> Delivery lock order as claim and lifecycle changes.
    var enabled = await db.Database.SqlQuery<bool>($"""
        SELECT ("IsEnabled" AND "ArchivedAt" IS NULL) AS "Value" FROM "Destinations"
        WHERE "Id" = {delivery.DestinationId} FOR UPDATE
        """).SingleAsync(cancellationToken);
    var now = clock.GetUtcNow();
    var owned = await db.Database.SqlQuery<Guid>($"""
        SELECT "Id" AS "Value" FROM "Deliveries"
        WHERE "Id" = {delivery.Id} AND "LeaseToken" = {token}
          AND "Status" = 'Processing' AND "LeaseExpiresAt" > {now}
        FOR UPDATE SKIP LOCKED
        """).ToListAsync(cancellationToken);
    if (owned.Count == 0) return false;
    db.Attach(delivery);
    delivery.Complete(clock, response.StatusCode, response.Error, response.Headers, response.Excerpt,
        response.RetryAfter, Random.Shared.NextDouble());
    if (!enabled) delivery.Pause();
    await db.SaveChangesAsync(cancellationToken);
    await HistoryNotifications.EventChanged(db, delivery.EventId, cancellationToken);
    await transaction.CommitAsync(cancellationToken);
    activity?.SetTag("delivery.committed", true);
    activity?.SetTag("delivery.status", delivery.Status);
    activity?.SetTag("http.response.status_code", response.StatusCode);
    OperationalTelemetry.DeliveryOutcomes.Add(1, new KeyValuePair<string, object?>("status", delivery.Status));
    OperationalTelemetry.AttemptDuration.Record(delivery.Attempts[^1].DurationMs!.Value,
        new KeyValuePair<string, object?>("status", delivery.Status));
    return true;
  }

  private async Task RecoverExpired(CancellationToken cancellationToken)
  {
    using var activity = OperationalTelemetry.Start("delivery.recover_leases");
    await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
    var now = clock.GetUtcNow();
    // Lock receivers first, including inactive/archived ones. Recovery must serialize with
    // pause/resume as well as completion without holding a Delivery lock while waiting on configuration.
    var destinations = await db.Destinations.FromSqlInterpolated($"""
        SELECT p.* FROM "Destinations" p
        WHERE EXISTS (SELECT 1 FROM "Deliveries" d WHERE d."DestinationId" = p."Id"
          AND d."Status" = 'Processing' AND (d."LeaseExpiresAt" <= {now} OR d."LeaseExpiresAt" IS NULL))
        ORDER BY p."Id" LIMIT 32 FOR UPDATE OF p SKIP LOCKED
        """).AsNoTracking().ToListAsync(cancellationToken);
    if (destinations.Count == 0) return;
    var destinationIds = destinations.Select(value => value.Id).ToArray();
    var expired = await db.Deliveries.FromSqlInterpolated($"""
        SELECT * FROM "Deliveries"
        WHERE "DestinationId" = ANY({destinationIds})
          AND "Status" = 'Processing' AND ("LeaseExpiresAt" <= {now} OR "LeaseExpiresAt" IS NULL)
        ORDER BY "LeaseExpiresAt" NULLS FIRST, "Id"
        LIMIT 32 FOR UPDATE SKIP LOCKED
        """).ToListAsync(cancellationToken);
    foreach (var delivery in expired)
    {
      await db.Entry(delivery).ReloadAsync(cancellationToken);
      await db.Entry(delivery).Collection(value => value.Attempts).LoadAsync(cancellationToken);
      delivery.Abandon(clock, Random.Shared.NextDouble());
      if (!destinations.Single(value => value.Id == delivery.DestinationId).IsEnabled) delivery.Pause();
    }
    await db.SaveChangesAsync(cancellationToken);
    foreach (var eventId in expired.Select(value => value.EventId).Distinct())
      await HistoryNotifications.EventChanged(db, eventId, cancellationToken);
    await transaction.CommitAsync(cancellationToken);
    activity?.SetTag("lease.recovered", expired.Count);
    OperationalTelemetry.LeaseRecoveries.Add(expired.Count);
  }
}
