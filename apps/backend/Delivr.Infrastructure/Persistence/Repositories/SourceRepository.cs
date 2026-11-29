using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Delivr.Infrastructure.Persistence.Repositories;

public sealed class SourceRepository(AppDbContext dbContext) : ISourceRepository
{
  public async Task<IReadOnlyList<Source>> List(
      Guid organizationId, Guid projectId, bool includeArchived, CancellationToken cancellationToken) =>
      await dbContext.Sources
          .Where(source => source.ProjectId == projectId
              && source.Project.OrganizationId == organizationId
              && (includeArchived || source.ArchivedAt == null))
          .OrderBy(source => source.CreatedAt)
          .ToListAsync(cancellationToken);

  public Task<Source?> GetById(
      Guid organizationId, Guid projectId, Guid sourceId, CancellationToken cancellationToken) =>
      dbContext.Sources.FirstOrDefaultAsync(
          source => source.Id == sourceId
              && source.ProjectId == projectId
              && source.Project.OrganizationId == organizationId,
          cancellationToken);

  public Task<Source?> GetAcceptingByRoutingKey(
      RoutingKey routingKey, DateTimeOffset now, CancellationToken cancellationToken) =>
      dbContext.Sources.FirstOrDefaultAsync(
          source => source.IsEnabled
              && source.ArchivedAt == null
              && source.Project.ArchivedAt == null
              && (source.RoutingKey == routingKey
                  || (source.PreviousRoutingKey == routingKey && source.PreviousRoutingKeyExpiresAt > now)),
          cancellationToken);

  public Task<bool> ProjectIsActive(Guid organizationId, Guid projectId, CancellationToken cancellationToken) =>
      dbContext.Projects.AnyAsync(
          project => project.Id == projectId
              && project.OrganizationId == organizationId
              && project.ArchivedAt == null,
          cancellationToken);

  public async Task Add(Source source, CancellationToken cancellationToken)
  {
    await dbContext.Sources.AddAsync(source, cancellationToken);
    await dbContext.SaveChangesAsync(cancellationToken);
  }

  public Task Update(Source source, CancellationToken cancellationToken) =>
      dbContext.SaveChangesAsync(cancellationToken);
}
