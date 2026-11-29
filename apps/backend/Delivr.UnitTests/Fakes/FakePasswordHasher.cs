using Delivr.Application.Abstractions.Security;

namespace Delivr.UnitTests.Fakes;

internal sealed class FakePasswordHasher : IPasswordHasher
{
  public string HashResult { get; set; } = "hashed-password";
  public PasswordVerification VerifyResult { get; set; }
  public string? LastHashedPassword { get; private set; }
  public string? LastVerifiedPassword { get; private set; }
  public string? LastVerifiedHash { get; private set; }

  public string Hash(string password)
  {
    LastHashedPassword = password;
    return HashResult;
  }

  public PasswordVerification Verify(string password, string hashedPassword)
  {
    LastVerifiedPassword = password;
    LastVerifiedHash = hashedPassword;
    return VerifyResult;
  }
}
