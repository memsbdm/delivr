namespace Delivr.Application.Abstractions.Security;

public interface ISigningSecretGenerator
{
  string Generate();
}
