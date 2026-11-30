namespace Delivr.Application.Abstractions.Security;

public sealed record ProtectedSecret(byte[] Ciphertext, string KeyVersion);

public interface ISecretProtector
{
  ProtectedSecret Protect(string plaintext);
  string Unprotect(ProtectedSecret secret);
}
