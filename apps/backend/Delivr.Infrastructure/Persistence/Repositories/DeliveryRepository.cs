using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Delivr.Infrastructure.Persistence.Repositories;

public sealed class DeliveryRepository(AppDbContext db, TimeProvider clock) : IDeliveryRepository
{
  // Single sequential processor only. Multi-worker claims and crash recovery belong to #9.
  public async Task<Delivery?> StartNext(CancellationToken cancellationToken)
  {
    var now = clock.GetUtcNow();
    var delivery = await db.Deliveries.Include(value => value.Event).Include(value => value.Destination)
        .Include(value => value.Attempts)
        .Where(value => (value.Status == "Pending" || value.Status == "Retrying")
            && value.NextAttemptAt <= now && value.Destination.IsEnabled && value.Destination.ArchivedAt == null)
        .OrderBy(value => value.NextAttemptAt).ThenBy(value => value.Id)
        .FirstOrDefaultAsync(cancellationToken);
    if (delivery is null) return null;
    db.Attempts.Add(delivery.Start(clock));
    await db.SaveChangesAsync(cancellationToken);
    return delivery;
  }

  public Task Save(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
