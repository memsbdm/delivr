using Delivr.Application.Abstractions.Persistence;
using Delivr.Application.Abstractions.Security;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using OneOf;

namespace Delivr.Application.Features.Auth;

public sealed record CreateUserCommand(string? FullName, string? Email, string? Password);
public sealed record EmailAlreadyTaken;

public sealed class CreateUserHandler(IUserRepository userRepository, IPasswordHasher passwordHasher)
{
  public async Task<OneOf<User, EmailAlreadyTaken, InvalidFullName, InvalidEmail, InvalidPassword>> Handle(
      CreateUserCommand command,
      CancellationToken cancellationToken)
  {
    var fullNameResult = FullName.Create(command.FullName);
    if (!fullNameResult.TryPickT0(out var fullName, out var invalidFullName))
    {
      return invalidFullName;
    }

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

    var organization = new Organization();
    var user = new User(organization.Id, fullName, email, passwordHasher.Hash(password.Value));

    return await userRepository.TryCreate(organization, user, cancellationToken)
        ? user
        : new EmailAlreadyTaken();
  }
}
