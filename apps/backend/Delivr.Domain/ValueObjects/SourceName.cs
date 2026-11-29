using OneOf;

namespace Delivr.Domain.ValueObjects;

public sealed record InvalidSourceName(string Message);

public sealed record SourceName
{
  public const int MaxLength = 100;
  public string Value { get; }

  private SourceName(string value) => Value = value;

  public static OneOf<SourceName, InvalidSourceName> Create(string? value)
  {
    var trimmed = value?.Trim();
    if (string.IsNullOrWhiteSpace(trimmed))
    {
      return new InvalidSourceName("Source name is required.");
    }

    return trimmed.Length > MaxLength
        ? new InvalidSourceName($"Source name must be at most {MaxLength} characters.")
        : new SourceName(trimmed);
  }
}
