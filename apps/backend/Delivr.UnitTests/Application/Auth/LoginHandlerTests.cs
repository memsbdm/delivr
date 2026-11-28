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
    _passwordHasher.VerifyResult = false;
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
    _passwordHasher.VerifyResult = true;
    var handler = CreateHandler();

    var result = await handler.Handle(
        new LoginCommand("user@example.com", "secret123"),
        CancellationToken.None);

    var success = Assert.IsType<LoginSuccess>(result.Value);
    Assert.Same(user, success.User);
  }

  private LoginHandler CreateHandler()
  {
    return new LoginHandler(_userRepository, _passwordHasher);
  }

  private static User CreateUser()
  {
    var email = Assert.IsType<Email>(Email.Create("user@example.com").Value);
    return new User(email, "stored-hash");
  }
}
