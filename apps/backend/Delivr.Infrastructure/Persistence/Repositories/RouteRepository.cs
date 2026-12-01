using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Delivr.Infrastructure.Persistence.Repositories;

public sealed class RouteRepository(AppDbContext dbContext) : IRouteRepository
{
  public async Task<IReadOnlyList<Route>> List(Guid organizationId, Guid projectId, CancellationToken cancellationToken) =>
      await dbContext.Routes.AsNoTracking()
          .Where(route => route.ProjectId == projectId && route.Project.OrganizationId == organizationId)
          .OrderBy(route => route.CreatedAt).ToListAsync(cancellationToken);

  public Task<bool> ProjectIsActive(Guid organizationId, Guid projectId, CancellationToken cancellationToken) =>
      dbContext.Projects.AnyAsync(project => project.Id == projectId && project.OrganizationId == organizationId && project.ArchivedAt == null, cancellationToken);

  public Task<bool> SourceIsActive(Guid organizationId, Guid projectId, Guid sourceId, CancellationToken cancellationToken) =>
      dbContext.Sources.AnyAsync(source => source.Id == sourceId && source.ProjectId == projectId
          && source.Project.OrganizationId == organizationId && source.ArchivedAt == null, cancellationToken);

  public Task<bool> DestinationIsActive(Guid organizationId, Guid projectId, Guid destinationId, CancellationToken cancellationToken) =>
      dbContext.Destinations.AnyAsync(destination => destination.Id == destinationId && destination.ProjectId == projectId
          && destination.Project.OrganizationId == organizationId && destination.ArchivedAt == null, cancellationToken);

  public async Task<AddRouteResult> Add(Route route, CancellationToken cancellationToken)
  {
    await dbContext.Routes.AddAsync(route, cancellationToken);
    try
    {
      await dbContext.SaveChangesAsync(cancellationToken);
      return AddRouteResult.Added;
    }
    catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
    {
      dbContext.Entry(route).State = EntityState.Detached;
      return AddRouteResult.Duplicate;
    }
  }

  public async Task<bool> Remove(Guid organizationId, Guid projectId, Guid routeId, CancellationToken cancellationToken)
  {
    var route = await dbContext.Routes.FirstOrDefaultAsync(candidate => candidate.Id == routeId
        && candidate.ProjectId == projectId && candidate.Project.OrganizationId == organizationId, cancellationToken);
    if (route is null) return false;
    dbContext.Routes.Remove(route);
    await dbContext.SaveChangesAsync(cancellationToken);
    return true;
  }
}
