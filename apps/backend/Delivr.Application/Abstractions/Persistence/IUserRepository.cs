using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;

namespace Delivr.Application.Abstractions.Persistence;

public interface IUserRepository
{
  Task<bool> TryCreate(
      Organization organization,
      User user,
      CancellationToken cancellationToken);
  Task<User?> GetUserByEmail(Email email, CancellationToken cancellationToken);
  Task<User?> GetUserById(Guid id, CancellationToken cancellationToken);
  Task UpdateUser(User user, CancellationToken cancellationToken);
}
