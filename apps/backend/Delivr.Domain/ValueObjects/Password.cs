using OneOf;

namespace Delivr.Domain.ValueObjects;

public class Password
{
  public string Value { get; }

  private Password(string value)
  {
    Value = value;
  }

  public static OneOf<Password, InvalidPassword> Create(string? value)
  {
    if (string.IsNullOrWhiteSpace(value))
    {
      return new InvalidPassword("Password cannot be empty.");
    }

    if (value.Length < 8)
    {
      return new InvalidPassword("Password must be at least 8 characters long.");
    }

    if (value.Length > 32)
    {
      return new InvalidPassword("Password must be at most 32 characters long.");
    }

    return new Password(value);
  }
}

public sealed record InvalidPassword(string Message);
