using Delivr.Domain.ValueObjects;

namespace Delivr.UnitTests.Domain.ValueObjects;

public class PasswordTests
{
  [Theory]
  [InlineData(null, "Password cannot be empty.")]
  [InlineData("", "Password cannot be empty.")]
  [InlineData("       ", "Password cannot be empty.")]
  [InlineData("1234567", "Password must be at least 8 characters long.")]
  [InlineData("1234567890123456789012345678901234567890123456789012345678901234567890123", "Password must be at most 32 characters long.")]
  public void CreateReturnsInvalidPasswordForInvalidValues(
      string? value,
      string expectedMessage)
  {
    var result = Password.Create(value);

    var error = Assert.IsType<InvalidPassword>(result.Value);
    Assert.Equal(expectedMessage, error.Message);
  }

  [Theory]
  [InlineData("12345678")]
  [InlineData("1234567890123456789012345678901")]
  public void CreateAcceptsBoundaryLengths(string value)
  {
    var result = Password.Create(value);

    var password = Assert.IsType<Password>(result.Value);
    Assert.Equal(value, password.Value);
  }
}
