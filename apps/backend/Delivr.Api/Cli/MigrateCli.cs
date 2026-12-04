using Delivr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Delivr.Api.Cli;

public static class MigrateCli
{
  public static async Task<int> Run(IServiceProvider services, CancellationToken cancellationToken)
  {
    try
    {
      await using var scope = services.CreateAsyncScope();
      var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
      await db.Database.MigrateAsync(cancellationToken);
      Console.WriteLine("Database migrations completed.");
      return 0;
    }
    catch (Exception)
    {
      // Database exceptions can contain credentials, connection strings or SQL parameters.
      Console.Error.WriteLine("Database migration failed. Check database connectivity and migration compatibility before retrying.");
      return 1;
    }
  }
}
