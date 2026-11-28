using OneOf;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Application.Abstractions.Security;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;

namespace Delivr.Application.Features.Auth;

public sealed record RegisterCommand(
    string? Email,
    string? Password);

public sealed record RegisterSuccess;
public sealed record EmailAlreadyTaken;

public class RegisterHandler(IUserRepository userRepository, IPasswordHasher passwordHasher)
{
  public async Task<OneOf<RegisterSuccess, EmailAlreadyTaken, InvalidEmail, InvalidPassword>> Handle(
      RegisterCommand command,
      CancellationToken cancellationToken)
  {
    var emailResult = Email.Create(command.Email);
    if (!emailResult.TryPickT0(out var email, out var invalidEmail))
    {
      return invalidEmail;
    }

    if (await userRepository.IsEmailTaken(email, cancellationToken))
    {
      return new EmailAlreadyTaken();
    }

    var passwordResult = Password.Create(command.Password);
    if (!passwordResult.TryPickT0(out var password, out var invalidPassword))
    {
      return invalidPassword;
    }

    var hashedPassword = passwordHasher.Hash(password.Value);
    var user = new User(email, hashedPassword);

    if (!await userRepository.TryCreateUser(user, cancellationToken))
    {
      return new EmailAlreadyTaken();
    }

    return new RegisterSuccess();
  }
}
