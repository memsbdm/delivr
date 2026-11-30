using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Delivr.Infrastructure.Persistence.Repositories;

public sealed class DestinationRepository(AppDbContext dbContext) : IDestinationRepository
{
  public async Task<IReadOnlyList<Destination>> List(
      Guid organizationId, Guid projectId, bool includeArchived, CancellationToken cancellationToken) =>
      await dbContext.Destinations
          .Where(destination => destination.ProjectId == projectId
              && destination.Project.OrganizationId == organizationId
              && (includeArchived || destination.ArchivedAt == null))
          .OrderBy(destination => destination.CreatedAt)
          .ToListAsync(cancellationToken);

  public Task<Destination?> GetById(
      Guid organizationId, Guid projectId, Guid destinationId, CancellationToken cancellationToken) =>
      dbContext.Destinations.FirstOrDefaultAsync(
          destination => destination.Id == destinationId
              && destination.ProjectId == projectId
              && destination.Project.OrganizationId == organizationId,
          cancellationToken);

  public Task<bool> ProjectIsActive(Guid organizationId, Guid projectId, CancellationToken cancellationToken) =>
      dbContext.Projects.AnyAsync(
          project => project.Id == projectId
              && project.OrganizationId == organizationId
              && project.ArchivedAt == null,
          cancellationToken);

  public async Task Add(Destination destination, CancellationToken cancellationToken)
  {
    await dbContext.Destinations.AddAsync(destination, cancellationToken);
    await dbContext.SaveChangesAsync(cancellationToken);
  }

  public Task Update(Destination destination, CancellationToken cancellationToken) =>
      dbContext.SaveChangesAsync(cancellationToken);
}
