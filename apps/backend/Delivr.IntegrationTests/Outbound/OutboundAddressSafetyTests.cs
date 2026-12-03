using System.Net;
using System.Net.Sockets;
using Delivr.Application.Abstractions.Outbound;
using Delivr.Application.Abstractions.Security;
using Delivr.Infrastructure;
using Delivr.Infrastructure.Outbound;
using Delivr.IntegrationTests.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Delivr.IntegrationTests.Outbound;

public sealed class OutboundAddressSafetyTests
{
  [Theory]
  [InlineData("0.0.0.0")]
  [InlineData("10.0.0.1")]
  [InlineData("100.64.0.1")]
  [InlineData("100.127.255.255")]
  [InlineData("127.0.0.1")]
  [InlineData("169.254.169.254")]
  [InlineData("168.63.129.16")]
  [InlineData("172.16.0.1")]
  [InlineData("172.31.255.255")]
  [InlineData("192.0.0.8")]
  [InlineData("192.0.2.1")]
  [InlineData("192.88.99.1")]
  [InlineData("192.168.1.1")]
  [InlineData("198.18.0.1")]
  [InlineData("198.19.255.255")]
  [InlineData("198.51.100.1")]
  [InlineData("203.0.113.1")]
  [InlineData("224.0.0.1")]
  [InlineData("240.0.0.1")]
  [InlineData("255.255.255.255")]
  [InlineData("::")]
  [InlineData("::1")]
  [InlineData("::ffff:10.0.0.1")]
  [InlineData("64:ff9b::a00:1")]
  [InlineData("100::1")]
  [InlineData("2001::1")]
  [InlineData("2001:db8::1")]
  [InlineData("2002:7f00:1::1")]
  [InlineData("3fff::1")]
  [InlineData("fc00::1")]
  [InlineData("fe80::1")]
  [InlineData("fec0::1")]
  [InlineData("ff02::1")]
  public async Task PublicHostnameResolvingToAnUnsafeAddressIsBlockedBeforeDialing(string address)
  {
    var dialed = false;
    var connector = new PublicHttpsConnector((_, _) => Task.FromResult(new[] { IPAddress.Parse(address) }),
        (_, _, _) => { dialed = true; throw new SocketException(); });
    await using var services = Services(connector);
    var response = await services.GetRequiredService<IOutboundDelivery>().Send(
        new(Guid.NewGuid(), Guid.NewGuid(), "https://receiver.example/webhook", [65], "text/plain", ControlledReceiver.SigningSecrets),
        CancellationToken.None);
    Assert.Equal("destination_blocked", response.Error);
    Assert.Null(response.StatusCode);
    Assert.False(dialed);
  }

  [Fact]
  public async Task AddressPinningDoesNotDisableTlsCertificateValidation()
  {
    var received = 0;
    await using var receiver = await ControlledReceiver.Start(_ =>
    {
      received++;
      return Task.CompletedTask;
    });
    var connector = new PublicHttpsConnector((_, _) => Task.FromResult(new[] { IPAddress.Parse("8.8.8.8") }),
        async (_, port, token) =>
        {
          var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
          await socket.ConnectAsync(IPAddress.Loopback, port, token);
          return new NetworkStream(socket, ownsSocket: true);
        });
    await using var services = Services(connector);
    var response = await services.GetRequiredService<IOutboundDelivery>().Send(
        new(Guid.NewGuid(), Guid.NewGuid(), receiver.Url, [65], "text/plain", ControlledReceiver.SigningSecrets), CancellationToken.None);
    Assert.Equal("network", response.Error);
    Assert.Null(response.StatusCode);
    Assert.Equal(0, received);
  }

  [Fact]
  public async Task EachAttemptResolvesAgainPinsItsAddressAndNeverFollowsRedirects()
  {
    var resolutions = 0;
    var dialed = new List<IPAddress>();
    var received = 0;
    await using var receiver = await ControlledReceiver.Start(context =>
    {
      received++;
      context.Response.StatusCode = received == 1 ? 204 : 302;
      context.Response.Headers.Location = "https://169.254.169.254/latest/meta-data";
      return Task.CompletedTask;
    });
    IPAddress[][] answers =
    [
      [IPAddress.Parse("8.8.4.4"), IPAddress.Parse("8.8.8.8")],
      [IPAddress.Loopback],
      [IPAddress.Parse("8.8.4.4"), IPAddress.Parse("10.0.0.1")],
      [],
      [IPAddress.Parse("2606:4700:4700::1111")]
    ];
    var connector = new PublicHttpsConnector((host, _) =>
    {
      Assert.Equal("receiver.example", host);
      return Task.FromResult(answers[resolutions++]);
    }, async (address, port, token) =>
    {
      dialed.Add(address);
      Assert.Equal(new Uri(receiver.Url).Port, port);
      if (address.Equals(IPAddress.Parse("8.8.4.4"))) throw new SocketException();
      // Model external routing to the controlled receiver, without replacing the safety callback.
      var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
      await socket.ConnectAsync(IPAddress.Loopback, port, token);
      return new NetworkStream(socket, ownsSocket: true);
    });
    await using var services = Services(connector, trustReceiver: true);
    var outbound = services.GetRequiredService<IOutboundDelivery>();
    var message = new OutboundMessage(Guid.NewGuid(), Guid.NewGuid(), receiver.Url, [65], "text/plain", ControlledReceiver.SigningSecrets);
    Assert.Equal(204, (await outbound.Send(message, CancellationToken.None)).StatusCode);
    for (var index = 0; index < 3; index++)
      Assert.Equal("destination_blocked", (await outbound.Send(message, CancellationToken.None)).Error);
    Assert.Equal(302, (await outbound.Send(message, CancellationToken.None)).StatusCode);
    Assert.Equal(5, resolutions);
    Assert.Equal(2, received);
    Assert.Equal(new[] { IPAddress.Parse("8.8.4.4"), IPAddress.Parse("8.8.8.8"), IPAddress.Parse("2606:4700:4700::1111") }, dialed);
  }

  private static ServiceProvider Services(PublicHttpsConnector connector, bool trustReceiver = false)
  {
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["ConnectionStrings:Delivr"] = "Host=unused;Database=unused"
    }).Build();
    var services = new ServiceCollection().AddLogging().AddInfrastructure(configuration);
    services.AddSingleton(connector);
    services.AddSingleton<ISecretProtector>(ControlledReceiver.SecretProtector);
    if (trustReceiver)
      services.AddHttpClient<IOutboundDelivery, HttpOutboundDelivery>().ConfigurePrimaryHttpMessageHandler((handler, _) =>
          ((SocketsHttpHandler)handler).SslOptions.RemoteCertificateValidationCallback = (_, _, _, _) => true);
    return services.BuildServiceProvider();
  }
}
