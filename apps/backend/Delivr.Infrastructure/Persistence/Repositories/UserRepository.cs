using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Delivr.Infrastructure.Persistence.Repositories;

public sealed class UserRepository(AppDbContext dbContext) : IUserRepository
{
  private readonly AppDbContext _dbContext = dbContext;

  public async Task<bool> TryCreate(
      Organization organization,
      User user,
      CancellationToken cancellationToken)
  {
    await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
    try
    {
      await _dbContext.Organizations.AddAsync(organization, cancellationToken);
      await _dbContext.Users.AddAsync(user, cancellationToken);
      await _dbContext.SaveChangesAsync(cancellationToken);
      await transaction.CommitAsync(cancellationToken);
      return true;
    }
    catch (DbUpdateException exception) when (
        exception.InnerException is PostgresException
        {
          SqlState: PostgresErrorCodes.UniqueViolation
        })
    {
      await transaction.RollbackAsync(cancellationToken);
      _dbContext.ChangeTracker.Clear();
      return false;
    }
  }

  public async Task<User?> GetUserByEmail(Email email, CancellationToken cancellationToken)
  {
    return await _dbContext.Users.FirstOrDefaultAsync(
        u => u.Email.Value == email.Value,
        cancellationToken);
  }

  public async Task<User?> GetUserById(Guid id, CancellationToken cancellationToken)
  {
    return await _dbContext.Users.FirstOrDefaultAsync(
        u => u.Id == id,
        cancellationToken);
  }

  public async Task UpdateUser(User user, CancellationToken cancellationToken)
  {
    _dbContext.Users.Update(user);
    await _dbContext.SaveChangesAsync(cancellationToken);
  }
}
