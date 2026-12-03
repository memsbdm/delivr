using System.Net;
using System.Net.Sockets;
using Delivr.Domain.ValueObjects;

namespace Delivr.Infrastructure.Outbound;

public sealed class PublicHttpsConnector
{
  private readonly Func<string, CancellationToken, Task<IPAddress[]>> resolve;
  private readonly Func<IPAddress, int, CancellationToken, ValueTask<Stream>> connect;

  public PublicHttpsConnector(Func<string, CancellationToken, Task<IPAddress[]>>? resolve = null,
      Func<IPAddress, int, CancellationToken, ValueTask<Stream>>? connect = null)
  {
    this.resolve = resolve ?? ((host, token) => Dns.GetHostAddressesAsync(host, token));
    this.connect = connect ?? ConnectAddress;
  }

  public async ValueTask<Stream> Connect(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
  {
    var addresses = await resolve(context.DnsEndPoint.Host, cancellationToken);
    // Reject the entire answer, including mixed public/private answers, before any connection.
    if (addresses.Length == 0 || addresses.Any(address => !DestinationUrl.IsPublicAddress(address)))
      throw new BlockedDestinationException();
    for (var index = 0; index < addresses.Length - 1; index++)
    {
      try
      {
        // Connect to these exact bytes, never resolve the hostname a second time.
        // SocketsHttpHandler still authenticates TLS against the original hostname.
        return await connect(addresses[index], context.DnsEndPoint.Port, cancellationToken);
      }
      catch (SocketException) { }
    }
    return await connect(addresses[^1], context.DnsEndPoint.Port, cancellationToken);
  }

  private static async ValueTask<Stream> ConnectAddress(IPAddress address, int port, CancellationToken cancellationToken)
  {
    var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
    try
    {
      await socket.ConnectAsync(new IPEndPoint(address, port), cancellationToken);
      return new NetworkStream(socket, ownsSocket: true);
    }
    catch
    {
      socket.Dispose();
      throw;
    }
  }
}

internal sealed class BlockedDestinationException : Exception;
