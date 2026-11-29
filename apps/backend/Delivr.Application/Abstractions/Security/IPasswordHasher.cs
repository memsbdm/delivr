namespace Delivr.Application.Abstractions.Security;

public interface IPasswordHasher
{
  string Hash(string password);
  PasswordVerification Verify(string password, string hashedPassword);
}

public enum PasswordVerification
{
  Failed,
  Success,
  SuccessRehashNeeded,
}
