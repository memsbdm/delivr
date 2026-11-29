using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Delivr.Infrastructure.Persistence.Repositories;

public sealed class ProjectRepository(AppDbContext dbContext) : IProjectRepository
{
  private readonly AppDbContext _dbContext = dbContext;

  public async Task<IReadOnlyList<Project>> List(
      Guid organizationId,
      bool includeArchived,
      CancellationToken cancellationToken)
  {
    return await _dbContext.Projects
        .Where(project => project.OrganizationId == organizationId
            && (includeArchived || project.ArchivedAt == null))
        .OrderBy(project => project.CreatedAt)
        .ToListAsync(cancellationToken);
  }

  public Task<Project?> GetById(Guid organizationId, Guid projectId, CancellationToken cancellationToken)
  {
    return _dbContext.Projects.FirstOrDefaultAsync(
        project => project.OrganizationId == organizationId && project.Id == projectId,
        cancellationToken);
  }

  public async Task<bool> TryCreate(Project project, CancellationToken cancellationToken)
  {
    _dbContext.Entry(project).Property("NormalizedName").CurrentValue = project.Name.NormalizedValue;
    await _dbContext.Projects.AddAsync(project, cancellationToken);
    return await TrySave(cancellationToken);
  }

  public async Task<bool> TryUpdate(Project project, CancellationToken cancellationToken)
  {
    _dbContext.Entry(project).Property("NormalizedName").CurrentValue = project.Name.NormalizedValue;
    return await TrySave(cancellationToken);
  }

  public async Task Update(Project project, CancellationToken cancellationToken)
  {
    await _dbContext.SaveChangesAsync(cancellationToken);
  }

  private async Task<bool> TrySave(CancellationToken cancellationToken)
  {
    try
    {
      await _dbContext.SaveChangesAsync(cancellationToken);
      return true;
    }
    catch (DbUpdateException exception) when (
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
    {
      _dbContext.ChangeTracker.Clear();
      return false;
    }
  }
}
