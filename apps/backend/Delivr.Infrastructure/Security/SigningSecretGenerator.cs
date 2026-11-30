using System.Security.Cryptography;
using Delivr.Application.Abstractions.Security;

namespace Delivr.Infrastructure.Security;

public sealed class SigningSecretGenerator : ISigningSecretGenerator
{
  public string Generate() => $"whsec_{Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))}";
}
