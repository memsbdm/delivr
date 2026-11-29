using Delivr.Application.Features.Auth;
using Delivr.Domain.ValueObjects;
using Delivr.UnitTests.Fakes;

namespace Delivr.UnitTests.Application.Auth;

public sealed class CreateUserHandlerTests
{
  private readonly FakeUserRepository _userRepository = new();
  private readonly FakePasswordHasher _passwordHasher = new();

  [Fact]
  public async Task HandleCreatesAnOrganizationAndUserAtomicallyThroughTheRepository()
  {
    var result = await CreateHandler().Handle(
        new CreateUserCommand(" Mehmet Badem ", "MBADEM@example.com", "secret123"),
        CancellationToken.None);

    Assert.IsType<Delivr.Domain.Entities.User>(result.Value);
    Assert.NotNull(_userRepository.CreatedOrganization);
    Assert.NotNull(_userRepository.CreatedUser);
    Assert.Equal(_userRepository.CreatedOrganization.Id, _userRepository.CreatedUser.OrganizationId);
    Assert.Equal("Mehmet Badem", _userRepository.CreatedUser.FullName.Value);
    Assert.Equal("mbadem@example.com", _userRepository.CreatedUser.Email.Value);
    Assert.Equal("hashed-password", _userRepository.CreatedUser.PasswordHash);
  }

  [Fact]
  public async Task HandleReturnsEmailAlreadyTakenWhenTheAtomicCreateLosesTheUniqueRace()
  {
    _userRepository.CreateSucceeds = false;

    var result = await CreateHandler().Handle(
        new CreateUserCommand("Mehmet Badem", "mbadem@example.com", "secret123"),
        CancellationToken.None);

    Assert.IsType<EmailAlreadyTaken>(result.Value);
  }

  [Fact]
  public async Task HandleValidatesTheFullNameBeforeProvisioning()
  {
    var result = await CreateHandler().Handle(
        new CreateUserCommand(" ", "mbadem@example.com", "secret123"),
        CancellationToken.None);

    Assert.IsType<InvalidFullName>(result.Value);
    Assert.Null(_userRepository.CreatedUser);
  }

  private CreateUserHandler CreateHandler() => new(_userRepository, _passwordHasher);
}
