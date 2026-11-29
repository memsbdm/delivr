using Delivr.Application.Abstractions.Security;
using Microsoft.AspNetCore.Identity;

namespace Delivr.Infrastructure.Security;

public sealed class PasswordHasher : IPasswordHasher
{
  private readonly PasswordHasher<object> _passwordHasher = new();

  public string Hash(string password)
  {
    return _passwordHasher.HashPassword(null!, password);
  }

  public PasswordVerification Verify(string password, string hashedPassword)
  {
    var result = _passwordHasher.VerifyHashedPassword(null!, hashedPassword, password);
    return result switch
    {
      PasswordVerificationResult.Success => PasswordVerification.Success,
      PasswordVerificationResult.SuccessRehashNeeded => PasswordVerification.SuccessRehashNeeded,
      _ => PasswordVerification.Failed,
    };
  }
}
