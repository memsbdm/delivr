using OneOf;

namespace Delivr.Domain.ValueObjects;

public sealed record InvalidDestinationName(string Message);

public sealed record DestinationName
{
  public const int MaxLength = 100;
  public string Value { get; }

  private DestinationName(string value) => Value = value;

  public static OneOf<DestinationName, InvalidDestinationName> Create(string? value)
  {
    var trimmed = value?.Trim();
    if (string.IsNullOrWhiteSpace(trimmed))
    {
      return new InvalidDestinationName("Destination name is required.");
    }

    return trimmed.Length > MaxLength
        ? new InvalidDestinationName($"Destination name must be at most {MaxLength} characters.")
        : new DestinationName(trimmed);
  }
}
