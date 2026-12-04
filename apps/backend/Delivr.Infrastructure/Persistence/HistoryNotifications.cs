using Microsoft.EntityFrameworkCore;

namespace Delivr.Infrastructure.Persistence;

internal static class HistoryNotifications
{
  // PostgreSQL releases NOTIFY only after COMMIT, and discards it on rollback.
  // Keep every payload bounded, even when a Destination pauses thousands of Deliveries.
  internal static Task EventChanged(AppDbContext db, Guid eventId, CancellationToken cancellationToken) =>
      db.Database.ExecuteSqlInterpolatedAsync($"""
          SELECT pg_notify('delivr_history', p."OrganizationId"::text || ':' || e."Id"::text)
          FROM "Events" e JOIN "Sources" s ON s."Id" = e."SourceId"
          JOIN "Projects" p ON p."Id" = s."ProjectId" WHERE e."Id" = {eventId}
          """, cancellationToken);

  internal static Task OrganizationChanged(AppDbContext db, Guid organizationId, CancellationToken cancellationToken) =>
      db.Database.ExecuteSqlInterpolatedAsync(
          $"SELECT pg_notify('delivr_history', {organizationId.ToString()} || ':')", cancellationToken);
}
