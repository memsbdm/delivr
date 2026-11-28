using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Delivr.Domain.Entities;

namespace Delivr.Infrastructure.Persistence.Interceptors;

public sealed class TimestampInterceptor(TimeProvider timeProvider) : SaveChangesInterceptor
{
  public override InterceptionResult<int> SavingChanges(
      DbContextEventData eventData,
      InterceptionResult<int> result)
  {
    SetTimestamps(eventData.Context);

    return base.SavingChanges(eventData, result);
  }

  public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
      DbContextEventData eventData,
      InterceptionResult<int> result,
      CancellationToken cancellationToken = default)
  {
    SetTimestamps(eventData.Context);

    return base.SavingChangesAsync(eventData, result, cancellationToken);
  }

  private void SetTimestamps(DbContext? dbContext)
  {
    if (dbContext == null)
    {
      return;
    }

    var now = timeProvider.GetUtcNow();

    foreach (var entry in dbContext.ChangeTracker.Entries<IHasTimestamps>())
    {
      if (entry.State == EntityState.Added)
      {
        entry.Entity.CreatedAt = now;
        entry.Entity.UpdatedAt = now;
      }
      else if (entry.State == EntityState.Modified)
      {
        entry.Entity.UpdatedAt = now;
      }
    }
  }
}
