using Delivr.Application.Features.Auth;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using Delivr.UnitTests.Fakes;

namespace Delivr.UnitTests.Application.Auth;

public class LoginHandlerTests
{
  private readonly FakeUserRepository _userRepository = new();
  private readonly FakePasswordHasher _passwordHasher = new();

  [Fact]
  public async Task HandleReturnsInvalidEmail()
  {
    var handler = CreateHandler();

    var result = await handler.Handle(
        new LoginCommand("invalid", "secret123"),
        CancellationToken.None);

    Assert.IsType<InvalidEmail>(result.Value);
  }

  [Fact]
  public async Task HandleReturnsInvalidPassword()
  {
    var handler = CreateHandler();

    var result = await handler.Handle(
        new LoginCommand("user@example.com", "short"),
        CancellationToken.None);

    Assert.IsType<InvalidPassword>(result.Value);
  }

  [Fact]
  public async Task HandleReturnsInvalidCredentialsWhenUserDoesNotExist()
  {
    var handler = CreateHandler();

    var result = await handler.Handle(
        new LoginCommand("user@example.com", "secret123"),
        CancellationToken.None);

    Assert.IsType<InvalidCredentials>(result.Value);
  }

  [Fact]
  public async Task HandleReturnsInvalidCredentialsWhenPasswordDoesNotMatch()
  {
    _userRepository.UserByEmail = CreateUser();
    _passwordHasher.VerifyResult = Delivr.Application.Abstractions.Security.PasswordVerification.Failed;
    var handler = CreateHandler();

    var result = await handler.Handle(
        new LoginCommand("user@example.com", "secret123"),
        CancellationToken.None);

    Assert.IsType<InvalidCredentials>(result.Value);
    Assert.Equal("secret123", _passwordHasher.LastVerifiedPassword);
    Assert.Equal("stored-hash", _passwordHasher.LastVerifiedHash);
  }

  [Fact]
  public async Task HandleReturnsTheUserWhenCredentialsAreValid()
  {
    var user = CreateUser();
    _userRepository.UserByEmail = user;
    _passwordHasher.VerifyResult = Delivr.Application.Abstractions.Security.PasswordVerification.Success;
    var handler = CreateHandler();

    var result = await handler.Handle(
        new LoginCommand("user@example.com", "secret123"),
        CancellationToken.None);

    Assert.Same(user, Assert.IsType<User>(result.Value));
  }

  [Fact]
  public async Task HandleRehashesThePasswordWhenTheStoredHashNeedsAnUpgrade()
  {
    var user = CreateUser();
    _userRepository.UserByEmail = user;
    _passwordHasher.VerifyResult =
        Delivr.Application.Abstractions.Security.PasswordVerification.SuccessRehashNeeded;
    _passwordHasher.HashResult = "upgraded-hash";

    var result = await CreateHandler().Handle(
        new LoginCommand("user@example.com", "secret123"),
        CancellationToken.None);

    Assert.IsType<User>(result.Value);
    Assert.Equal("upgraded-hash", user.PasswordHash);
    Assert.True(_userRepository.Updated);
  }

  private LoginHandler CreateHandler()
  {
    return new LoginHandler(_userRepository, _passwordHasher);
  }

  private static User CreateUser()
  {
    var email = Assert.IsType<Email>(Email.Create("user@example.com").Value);
    var fullName = Assert.IsType<FullName>(FullName.Create("Mehmet Badem").Value);
    return new User(Guid.CreateVersion7(), fullName, email, "stored-hash");
  }
}
