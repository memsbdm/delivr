using System.Security.Cryptography;
using OneOf;

namespace Delivr.Domain.ValueObjects;

public sealed record InvalidRoutingKey(string Message);

public sealed record RoutingKey
{
  public const int Length = 43;
  public string Value { get; }

  private RoutingKey(string value) => Value = value;

  public static RoutingKey Generate()
  {
    Span<byte> bytes = stackalloc byte[32];
    RandomNumberGenerator.Fill(bytes);
    return new RoutingKey(Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_'));
  }

  public static OneOf<RoutingKey, InvalidRoutingKey> Create(string? value)
  {
    if (value is null || value.Length != Length
        || value.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '-' and not '_'))
    {
      return new InvalidRoutingKey("Routing key is invalid.");
    }

    return new RoutingKey(value);
  }
}
