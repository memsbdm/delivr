using Delivr.Application.Abstractions.Persistence;
using Delivr.Application.Abstractions.Security;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using OneOf;

namespace Delivr.Application.Features.Auth;

public sealed record LoginCommand(
    string? Email,
    string? Password);

public sealed record InvalidCredentials;

public class LoginHandler(IUserRepository userRepository, IPasswordHasher passwordHasher)
{
  public async Task<OneOf<User, InvalidCredentials, InvalidEmail, InvalidPassword>> Handle(
      LoginCommand command,
      CancellationToken cancellationToken)
  {
    var emailResult = Email.Create(command.Email);
    if (!emailResult.TryPickT0(out var email, out var invalidEmail))
    {
      return invalidEmail;
    }

    var passwordResult = Password.Create(command.Password);
    if (!passwordResult.TryPickT0(out var password, out var invalidPassword))
    {
      return invalidPassword;
    }

    var user = await userRepository.GetUserByEmail(email, cancellationToken);
    if (user == null)
    {
      return new InvalidCredentials();
    }

    var verification = passwordHasher.Verify(password.Value, user.PasswordHash);
    if (verification == PasswordVerification.Failed)
    {
      return new InvalidCredentials();
    }

    if (verification == PasswordVerification.SuccessRehashNeeded)
    {
      user.PasswordHash = passwordHasher.Hash(password.Value);
      await userRepository.UpdateUser(user, cancellationToken);
    }

    return user;
  }
}
