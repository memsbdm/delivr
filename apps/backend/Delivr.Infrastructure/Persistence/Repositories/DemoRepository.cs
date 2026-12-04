using System.Security.Cryptography;
using System.Text;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Application.Features.Demo;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace Delivr.Infrastructure.Persistence.Repositories;

public sealed class DemoRepository(AppDbContext db, TimeProvider clock) : IDemoRepository
{
  public Task<DemoState?> Get(Guid sessionId, CancellationToken cancellationToken) =>
      db.DemoSessions.AsNoTracking().Where(session => session.Id == sessionId && session.ExpiresAt > clock.GetUtcNow())
          .Select(session => new DemoState(session.Id, session.OrganizationId,
              db.Projects.Where(project => project.OrganizationId == session.OrganizationId).Select(project => project.Id).Single(),
              "/ingress/" + db.Sources.Where(source => source.Project.OrganizationId == session.OrganizationId).Select(source => source.RoutingKey.Value).Single(),
              session.ExpiresAt,
              db.Destinations.Where(destination => destination.Project.OrganizationId == session.OrganizationId).Select(destination => destination.SimulatorMode!).Single(),
              db.Events.Count(value => value.Source.Project.OrganizationId == session.OrganizationId)))
          .SingleOrDefaultAsync(cancellationToken);

  public async Task<OneOf<DemoState, DemoRateLimited>> Create(Guid? resetSessionId, string clientAddress,
      DemoScenario scenario, CancellationToken cancellationToken)
  {
    await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
    if (!await TakeRate(db, "provision:" + AddressKey(clientAddress), clock.GetUtcNow(), TimeSpan.FromHours(1), 5, cancellationToken))
      return new DemoRateLimited();
    if (resetSessionId.HasValue)
    {
      var previous = await db.DemoSessions.FromSql($"""SELECT * FROM "DemoSessions" WHERE "Id" = {resetSessionId.Value} FOR UPDATE""")
          .SingleOrDefaultAsync(cancellationToken);
      if (previous is not null)
        await DeleteOrganizations([previous.OrganizationId], cancellationToken);
    }
    var (organization, project, source, destination, route, session) = scenario;
    db.AddRange(organization, project, source, destination, route, session);
    db.Entry(project).Property("NormalizedName").CurrentValue = project.Name.NormalizedValue;
    await db.SaveChangesAsync(cancellationToken);
    await transaction.CommitAsync(cancellationToken);
    return new DemoState(session.Id, organization.Id, project.Id, $"/ingress/{source.RoutingKey.Value}", session.ExpiresAt, destination.SimulatorMode!, 0);
  }

  public async Task<bool> SetMode(Guid sessionId, SimulatorMode mode, CancellationToken cancellationToken) =>
      await db.Destinations.Where(destination => db.DemoSessions.Any(session => session.Id == sessionId
              && session.ExpiresAt > clock.GetUtcNow() && session.OrganizationId == destination.Project.OrganizationId))
          .ExecuteUpdateAsync(setters => setters.SetProperty(destination => destination.SimulatorMode, mode.Value), cancellationToken) == 1;

  public async Task<int> DeleteExpired(CancellationToken cancellationToken)
  {
    await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
    var now = clock.GetUtcNow();
    var expired = await db.DemoSessions.FromSql($"""
        SELECT * FROM "DemoSessions" WHERE "ExpiresAt" <= {now} ORDER BY "ExpiresAt" LIMIT 32 FOR UPDATE SKIP LOCKED
        """).AsNoTracking().ToListAsync(cancellationToken);
    var ids = expired.Select(session => session.OrganizationId).ToArray();
    await DeleteOrganizations(ids, cancellationToken);
    await db.Database.ExecuteSqlInterpolatedAsync($"""
        DELETE FROM "DemoRateWindows" WHERE "Key" IN
          (SELECT "Key" FROM "DemoRateWindows" WHERE "ExpiresAt" <= {now} LIMIT 256 FOR UPDATE SKIP LOCKED)
        """, cancellationToken);
    await transaction.CommitAsync(cancellationToken);
    return expired.Count;
  }

  private async Task DeleteOrganizations(Guid[] ids, CancellationToken cancellationToken)
  {
    // Respect Destination-before-Delivery ordering shared by claim and completion.
    await db.Destinations.FromSql($"""
        SELECT d.* FROM "Destinations" d JOIN "Projects" p ON p."Id" = d."ProjectId"
        WHERE p."OrganizationId" = ANY({ids}) ORDER BY d."Id" FOR UPDATE OF d
        """).AsNoTracking().ToListAsync(cancellationToken);
    await db.Events.Where(value => ids.Contains(value.Source.Project.OrganizationId)).ExecuteDeleteAsync(cancellationToken);
    await db.Organizations.Where(value => ids.Contains(value.Id)).ExecuteDeleteAsync(cancellationToken);
  }

  internal static string AddressKey(string address) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(address)));

  internal static async Task<bool> TakeRate(AppDbContext db, string key, DateTimeOffset now, TimeSpan window, int limit,
      CancellationToken cancellationToken) =>
      await db.Database.ExecuteSqlInterpolatedAsync($"""
          INSERT INTO "DemoRateWindows" ("Key", "ExpiresAt", "Count") VALUES ({key}, {now + window}, 1)
          ON CONFLICT ("Key") DO UPDATE SET
            "Count" = CASE WHEN "DemoRateWindows"."ExpiresAt" <= {now} THEN 1 ELSE "DemoRateWindows"."Count" + 1 END,
            "ExpiresAt" = CASE WHEN "DemoRateWindows"."ExpiresAt" <= {now} THEN {now + window} ELSE "DemoRateWindows"."ExpiresAt" END
          WHERE "DemoRateWindows"."ExpiresAt" <= {now} OR "DemoRateWindows"."Count" < {limit}
          """, cancellationToken) == 1;
}
