using Delivr.Domain.ValueObjects;

namespace Delivr.UnitTests.Domain.ValueObjects;

public class EmailTests
{
  [Theory]
  [InlineData(null, "Email cannot be empty.")]
  [InlineData("", "Email cannot be empty.")]
  [InlineData("   ", "Email cannot be empty.")]
  [InlineData("invalid", "Email must contain '@' symbol.")]
  [InlineData("@example.com", "Email must have characters before and after '@' symbol.")]
  [InlineData("user@", "Email must have characters before and after '@' symbol.")]
  public void CreateReturnsInvalidEmailForInvalidValues(
      string? value,
      string expectedMessage)
  {
    var result = Email.Create(value);

    var error = Assert.IsType<InvalidEmail>(result.Value);
    Assert.Equal(expectedMessage, error.Message);
  }

  [Fact]
  public void CreateRejectsAnEmailLongerThan254Characters()
  {
    var value = $"{new string('a', 249)}@x.com";

    var result = Email.Create(value);

    var error = Assert.IsType<InvalidEmail>(result.Value);
    Assert.Equal("Email must be at most 254 characters long.", error.Message);
  }

  [Fact]
  public void CreateAcceptsAnEmailWith254Characters()
  {
    var value = $"{new string('a', 248)}@x.com";

    var result = Email.Create(value);

    var email = Assert.IsType<Email>(result.Value);
    Assert.Equal(value, email.Value);
  }

  [Fact]
  public void CreateTrimsAndNormalizesAValidEmail()
  {
    var result = Email.Create("  User@Example.COM  ");

    var email = Assert.IsType<Email>(result.Value);
    Assert.Equal("user@example.com", email.Value);
  }
}
