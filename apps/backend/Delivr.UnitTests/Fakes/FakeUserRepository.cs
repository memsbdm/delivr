using Delivr.Application.Abstractions.Persistence;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;

namespace Delivr.UnitTests.Fakes;

internal sealed class FakeUserRepository : IUserRepository
{
  public bool CreateSucceeds { get; set; } = true;
  public Organization? CreatedOrganization { get; private set; }
  public User? CreatedUser { get; private set; }
  public User? UserByEmail { get; set; }
  public User? UserById { get; set; }
  public bool Updated { get; private set; }

  public Task<bool> TryCreate(
      Organization organization,
      User user,
      CancellationToken cancellationToken)
  {
    CreatedOrganization = organization;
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

  public Task UpdateUser(User user, CancellationToken cancellationToken)
  {
    Updated = true;
    return Task.CompletedTask;
  }
}
