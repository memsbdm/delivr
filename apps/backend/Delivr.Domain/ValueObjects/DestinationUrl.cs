using System.Net;
using System.Net.Sockets;
using OneOf;

namespace Delivr.Domain.ValueObjects;

public sealed record InvalidDestinationUrl(string Message);

public sealed record DestinationUrl
{
  public const int MaxLength = 2048;
  public string Value { get; }

  private DestinationUrl(string value) => Value = value;

  // Historical configuration stays readable when network policy tightens.
  // This does not authorize an outbound request; the transport validates again.
  public static DestinationUrl Restore(string value) => new(value);

  public static OneOf<DestinationUrl, InvalidDestinationUrl> Create(string? value)
  {
    var trimmed = value?.Trim();
    if (string.IsNullOrWhiteSpace(trimmed))
    {
      return new InvalidDestinationUrl("Destination URL is required.");
    }

    if (trimmed.Length > MaxLength)
    {
      return new InvalidDestinationUrl($"Destination URL must be at most {MaxLength} characters.");
    }

    if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
        || uri.Scheme != Uri.UriSchemeHttps
        || string.IsNullOrWhiteSpace(uri.Host)
        || !string.IsNullOrEmpty(uri.UserInfo))
    {
      return new InvalidDestinationUrl("Destination URL must be an absolute HTTPS URL without credentials.");
    }

    if (IsReservedHost(uri.Host))
    {
      return new InvalidDestinationUrl("Destination URL must use a public network host.");
    }

    return new DestinationUrl(uri.AbsoluteUri);
  }

  private static bool IsReservedHost(string host)
  {
    var normalized = host.TrimEnd('.').Trim('[', ']');
    if (IPAddress.TryParse(normalized, out var address))
    {
      return !IsPublicAddress(address);
    }

    if (normalized.Equals("localhost", StringComparison.OrdinalIgnoreCase)
        || normalized.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
        || normalized.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
        || !normalized.Contains('.'))
    {
      return true;
    }

    return false;
  }

  public static bool IsPublicAddress(IPAddress address)
  {
    if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
    if (address.AddressFamily == AddressFamily.InterNetworkV6)
    {
      var bytes = address.GetAddressBytes();
      // Only global unicast; exclude special-purpose, documentation, and transition ranges.
      return (bytes[0] & 0xe0) == 0x20
          && !(bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] < 2)
          && !(bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0d && bytes[3] == 0xb8)
          && !(bytes[0] == 0x20 && bytes[1] == 0x02)
          && !(bytes[0] == 0x3f && bytes[1] == 0xff && (bytes[2] & 0xf0) == 0);
    }

    var octets = address.GetAddressBytes();
    return octets[0] != 0
        && octets[0] != 10
        && octets[0] != 127
        && !(octets[0] == 100 && octets[1] is >= 64 and <= 127)
        && !(octets[0] == 169 && octets[1] == 254)
        && !(octets[0] == 172 && octets[1] is >= 16 and <= 31)
        && !(octets[0] == 192 && octets[1] == 0 && octets[2] is 0 or 2)
        && !(octets[0] == 192 && octets[1] == 88 && octets[2] == 99)
        && !(octets[0] == 192 && octets[1] == 168)
        && !address.Equals(IPAddress.Parse("168.63.129.16"))
        && !(octets[0] == 198 && octets[1] is 18 or 19)
        && !(octets[0] == 198 && octets[1] == 51 && octets[2] == 100)
        && !(octets[0] == 203 && octets[1] == 0 && octets[2] == 113)
        && octets[0] < 224;
  }
}
