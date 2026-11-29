using OneOf;

namespace Delivr.Domain.ValueObjects;

public sealed class FullName
{
  public string Value { get; }

  private FullName(string value)
  {
    Value = value;
  }

  public static OneOf<FullName, InvalidFullName> Create(string? value)
  {
    if (string.IsNullOrWhiteSpace(value))
    {
      return new InvalidFullName("Full name cannot be empty.");
    }

    value = value.Trim();
    if (value.Length > 100)
    {
      return new InvalidFullName("Full name must be at most 100 characters long.");
    }

    return new FullName(value);
  }
}

public sealed record InvalidFullName(string Message);
