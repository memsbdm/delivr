using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Delivr.Application.Abstractions.Security;
using Delivr.Infrastructure.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Delivr.IntegrationTests.Infrastructure;

public sealed class ControlledReceiver : IAsyncDisposable
{
  public const string SigningSecret = "whsec_AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=";
  public static ISecretProtector SecretProtector { get; } = new AesGcmSecretProtector(Options.Create(new SecretEncryptionOptions
  {
    ActiveKeyVersion = "test",
    Keys = new Dictionary<string, string> { ["test"] = Convert.ToBase64String(new byte[32]) }
  }));
  public static IReadOnlyList<ProtectedSecret> SigningSecrets => [SecretProtector.Protect(SigningSecret)];

  private readonly WebApplication _app;
  private readonly X509Certificate2 _certificate;
  public string Url { get; }

  private ControlledReceiver(WebApplication app, X509Certificate2 certificate)
  {
    _app = app;
    _certificate = certificate;
    var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
    Url = $"https://receiver.example:{new Uri(address).Port}/webhook";
  }

  public static async Task<ControlledReceiver> Start(Func<HttpContext, Task> handle)
  {
    using var key = RSA.Create(2048);
    var request = new CertificateRequest("CN=receiver.example", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1));
    var builder = WebApplication.CreateBuilder();
    builder.Logging.ClearProviders();
    builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(certificate)));
    var app = builder.Build();
    app.MapPost("/webhook", handle);
    await app.StartAsync();
    return new(app, certificate);
  }

  public void Connect(HttpMessageHandler handler, IServiceProvider services)
  {
    var sockets = (SocketsHttpHandler)handler;
    sockets.UseProxy = false;
    sockets.SslOptions.RemoteCertificateValidationCallback = (_, _, _, _) => true;
    sockets.ConnectCallback = async (context, cancellationToken) =>
    {
      var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
      try
      {
        await socket.ConnectAsync(IPAddress.Loopback, context.DnsEndPoint.Port, cancellationToken);
        return new NetworkStream(socket, ownsSocket: true);
      }
      catch
      {
        socket.Dispose();
        throw;
      }
    };
  }

  public async ValueTask DisposeAsync()
  {
    await _app.DisposeAsync();
    _certificate.Dispose();
  }
}
