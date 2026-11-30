using Delivr.Application.Abstractions.Security;
using Delivr.Infrastructure.Security;
using Microsoft.Extensions.Options;

namespace Delivr.IntegrationTests.Security;

public sealed class AesGcmSecretProtectorTests
{
  private const string FirstKey = "MDEyMzQ1Njc4OWFiY2RlZjAxMjM0NTY3ODlhYmNkZWY=";
  private const string SecondKey = "ZmVkY2JhOTg3NjU0MzIxMGZlZGNiYTk4NzY1NDMyMTA=";

  [Fact]
  public void RetainedKeyVersionsCanReadExistingCiphertextAfterRotation()
  {
    var firstProtector = Create("v1", new() { ["v1"] = FirstKey });
    var encrypted = firstProtector.Protect("whsec_example");
    var rotatedProtector = Create("v2", new() { ["v1"] = FirstKey, ["v2"] = SecondKey });

    Assert.Equal("v1", encrypted.KeyVersion);
    Assert.Equal("whsec_example", rotatedProtector.Unprotect(encrypted));
    Assert.Equal("v2", rotatedProtector.Protect("new secret").KeyVersion);
  }

  [Fact]
  public void MissingCiphertextKeyVersionFailsExplicitly()
  {
    var firstProtector = Create("v1", new() { ["v1"] = FirstKey });
    var encrypted = firstProtector.Protect("whsec_example");
    var withoutOldKey = Create("v2", new() { ["v2"] = SecondKey });

    var exception = Assert.Throws<InvalidOperationException>(() => withoutOldKey.Unprotect(encrypted));

    Assert.Contains("v1", exception.Message, StringComparison.Ordinal);
  }

  private static AesGcmSecretProtector Create(string activeVersion, Dictionary<string, string> keys) =>
      new(Options.Create(new SecretEncryptionOptions { ActiveKeyVersion = activeVersion, Keys = keys }));
}
