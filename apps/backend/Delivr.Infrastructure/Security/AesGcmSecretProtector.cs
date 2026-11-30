using System.Security.Cryptography;
using System.Text;
using Delivr.Application.Abstractions.Security;
using Microsoft.Extensions.Options;

namespace Delivr.Infrastructure.Security;

public sealed class AesGcmSecretProtector : ISecretProtector
{
  private const int NonceSize = 12;
  private const int TagSize = 16;
  private readonly string activeKeyVersion;
  private readonly Dictionary<string, byte[]> keys;

  public AesGcmSecretProtector(IOptions<SecretEncryptionOptions> options)
  {
    activeKeyVersion = options.Value.ActiveKeyVersion;
    keys = options.Value.Keys.ToDictionary(
        pair => pair.Key,
        pair => Convert.FromBase64String(pair.Value),
        StringComparer.Ordinal);
    if (string.IsNullOrWhiteSpace(activeKeyVersion) || !keys.ContainsKey(activeKeyVersion))
    {
      throw new InvalidOperationException("The active secret-encryption key version is not configured.");
    }

    if (keys.Any(pair => pair.Value.Length != 32))
    {
      throw new InvalidOperationException("Secret-encryption keys must be 32 bytes encoded as Base64.");
    }
  }

  public ProtectedSecret Protect(string plaintext)
  {
    var nonce = RandomNumberGenerator.GetBytes(NonceSize);
    var plaintextBytes = Encoding.UTF8.GetBytes(plaintext);
    var ciphertext = new byte[plaintextBytes.Length];
    var tag = new byte[TagSize];
    using var aes = new AesGcm(keys[activeKeyVersion], TagSize);
    aes.Encrypt(nonce, plaintextBytes, ciphertext, tag, Encoding.UTF8.GetBytes(activeKeyVersion));
    return new ProtectedSecret([.. nonce, .. tag, .. ciphertext], activeKeyVersion);
  }

  public string Unprotect(ProtectedSecret secret)
  {
    if (!keys.TryGetValue(secret.KeyVersion, out var key))
    {
      throw new InvalidOperationException($"Secret-encryption key version '{secret.KeyVersion}' is not configured.");
    }

    if (secret.Ciphertext.Length < NonceSize + TagSize)
    {
      throw new CryptographicException("The encrypted secret is malformed.");
    }

    var nonce = secret.Ciphertext.AsSpan(0, NonceSize);
    var tag = secret.Ciphertext.AsSpan(NonceSize, TagSize);
    var ciphertext = secret.Ciphertext.AsSpan(NonceSize + TagSize);
    var plaintext = new byte[ciphertext.Length];
    using var aes = new AesGcm(key, TagSize);
    aes.Decrypt(nonce, ciphertext, tag, plaintext, Encoding.UTF8.GetBytes(secret.KeyVersion));
    return Encoding.UTF8.GetString(plaintext);
  }
}
