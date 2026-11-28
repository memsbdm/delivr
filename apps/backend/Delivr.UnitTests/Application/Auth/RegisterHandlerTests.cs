using Delivr.Application.Features.Auth;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using Delivr.UnitTests.Fakes;

namespace Delivr.UnitTests.Application.Auth;

public class RegisterHandlerTests
{
  private readonly FakeUserRepository _userRepository = new();
  private readonly FakePasswordHasher _passwordHasher = new();

  [Fact]
  public async Task HandleReturnsInvalidEmail()
  {
    var handler = CreateHandler();

    var result = await handler.Handle(
        new RegisterCommand("invalid", "secret123"),
        CancellationToken.None);

    Assert.IsType<InvalidEmail>(result.Value);
    Assert.Null(_userRepository.CreatedUser);
  }

  [Fact]
  public async Task HandleReturnsEmailAlreadyTaken()
  {
    _userRepository.EmailTaken = true;
    var handler = CreateHandler();

    var result = await handler.Handle(
        new RegisterCommand("user@example.com", "secret123"),
        CancellationToken.None);

    Assert.IsType<EmailAlreadyTaken>(result.Value);
    Assert.Null(_userRepository.CreatedUser);
  }

  [Fact]
  public async Task HandleReturnsInvalidPassword()
  {
    var handler = CreateHandler();

    var result = await handler.Handle(
        new RegisterCommand("user@example.com", "short"),
        CancellationToken.None);

    Assert.IsType<InvalidPassword>(result.Value);
    Assert.Null(_userRepository.CreatedUser);
  }

  [Fact]
  public async Task HandleHashesThePasswordAndCreatesTheUser()
  {
    var handler = CreateHandler();

    var result = await handler.Handle(
        new RegisterCommand("User@Example.com", "secret123"),
        CancellationToken.None);

    Assert.IsType<RegisterSuccess>(result.Value);
    Assert.Equal("secret123", _passwordHasher.LastHashedPassword);

    var createdUser = Assert.IsType<User>(_userRepository.CreatedUser);
    Assert.Equal("user@example.com", createdUser.Email.Value);
    Assert.Equal(_passwordHasher.HashResult, createdUser.PasswordHash);
  }

  [Fact]
  public async Task HandleReturnsEmailAlreadyTakenWhenCreationLosesARace()
  {
    _userRepository.CreateSucceeds = false;
    var handler = CreateHandler();

    var result = await handler.Handle(
        new RegisterCommand("user@example.com", "secret123"),
        CancellationToken.None);

    Assert.IsType<EmailAlreadyTaken>(result.Value);
  }

  private RegisterHandler CreateHandler()
  {
    return new RegisterHandler(_userRepository, _passwordHasher);
  }
}
