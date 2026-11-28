using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;

namespace Delivr.UnitTests.Fakes;

internal sealed class FakeUserRepository : IUserRepository
{
  public bool EmailTaken { get; set; }
  public bool CreateSucceeds { get; set; } = true;
  public User? UserByEmail { get; set; }
  public User? UserById { get; set; }
  public User? CreatedUser { get; private set; }

  public Task<bool> IsEmailTaken(Email email, CancellationToken cancellationToken)
  {
    return Task.FromResult(EmailTaken);
  }

  public Task<bool> TryCreateUser(User user, CancellationToken cancellationToken)
  {
    CreatedUser = user;
    return Task.FromResult(CreateSucceeds);
  }

  public Task<User?> GetUserByEmail(Email email, CancellationToken cancellationToken)
  {
    return Task.FromResult(UserByEmail);
  }

  public Task<User?> GetUserById(Guid id, CancellationToken cancellationToken)
  {
    return Task.FromResult(UserById);
  }
}
