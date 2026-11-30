namespace Delivr.Infrastructure.Security;

public sealed class SecretEncryptionOptions
{
  public const string SectionName = "SecretEncryption";
  public string ActiveKeyVersion { get; set; } = string.Empty;
  public Dictionary<string, string> Keys { get; set; } = [];
}
