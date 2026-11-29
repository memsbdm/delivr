using OneOf;

namespace Delivr.Domain.ValueObjects;

public sealed record InvalidProjectName(string Message);

public sealed record ProjectName
{
  public const int MaxLength = 100;

  public string Value { get; }
  public string NormalizedValue => Value.ToUpperInvariant();

  private ProjectName(string value)
  {
    Value = value;
  }

  public static OneOf<ProjectName, InvalidProjectName> Create(string? value)
  {
    var trimmed = value?.Trim();
    if (string.IsNullOrWhiteSpace(trimmed))
    {
      return new InvalidProjectName("Project name is required.");
    }

    if (trimmed.Length > MaxLength)
    {
      return new InvalidProjectName($"Project name must be at most {MaxLength} characters.");
    }

    return new ProjectName(trimmed);
  }
}
