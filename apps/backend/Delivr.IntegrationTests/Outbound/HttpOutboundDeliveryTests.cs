using System.Security.Cryptography;
using Delivr.Application.Abstractions.Outbound;
using Delivr.Application.Abstractions.Security;
using Delivr.Domain.Entities;
using Delivr.Infrastructure;
using Delivr.Infrastructure.Outbound;
using Delivr.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Delivr.IntegrationTests.Outbound;

public sealed class HttpOutboundDeliveryTests
{
  [Theory]
  [InlineData("empty")]
  [InlineData("malformed")]
  [InlineData("missing-key")]
  public async Task SigningConfigurationFailureNeverFallsBackToUnsignedRequests(string failure)
  {
    var received = 0;
    await using var receiver = await ControlledReceiver.Start(_ =>
    {
      received++;
      return Task.CompletedTask;
    });
    await using var services = Services(receiver, TimeProvider.System);
    IReadOnlyList<ProtectedSecret> secrets = failure switch
    {
      "empty" => [],
      "malformed" => [new([1], "test")],
      _ => [new([1], "missing")]
    };
    var exception = await Record.ExceptionAsync(() => services.GetRequiredService<IOutboundDelivery>().Send(
        new(Guid.NewGuid(), Guid.NewGuid(), receiver.Url, [], "text/plain", secrets), CancellationToken.None));
    Assert.True(exception is InvalidOperationException or CryptographicException);
    Assert.Equal(0, received);
  }

  [Theory]
  [InlineData("http://receiver.example/webhook")]
  [InlineData("https://127.0.0.1/webhook")]
  [InlineData("https://2130706433/webhook")]
  [InlineData("https://0x7f000001/webhook")]
  [InlineData("https://169.254.169.254/latest/meta-data")]
  [InlineData("https://[::ffff:127.0.0.1]/webhook")]
  [InlineData("https://[64:ff9b::7f00:1]/webhook")]
  [InlineData("https://168.63.129.16/webhook")]
  public async Task UnsafeUrlsNeverReachTheReceiver(string url)
  {
    var received = 0;
    await using var receiver = await ControlledReceiver.Start(context =>
    {
      received++;
      context.Response.StatusCode = 204;
      return Task.CompletedTask;
    });
    await using var services = Services(receiver, TimeProvider.System);
    var response = await services.GetRequiredService<IOutboundDelivery>().Send(
        new(Guid.NewGuid(), Guid.NewGuid(), url, [], "text/plain", ControlledReceiver.SigningSecrets), CancellationToken.None);
    Assert.Equal("destination_blocked", response.Error);
    Assert.Null(response.StatusCode);
    Assert.Equal(0, received);
  }

  [Fact]
  public async Task StandardHeadersSignTheExactBinaryBodyWithAFreshTimestampOnRetry()
  {
    var deliveryId = Guid.Parse("0193e49f-6200-7000-8000-000000000042");
    var clock = new FakeTimeProvider(DateTimeOffset.FromUnixTimeSeconds(1735689600));
    var signatures = new List<string>();
    await using var receiver = await ControlledReceiver.Start(async context =>
    {
      Assert.Equal(deliveryId.ToString(), context.Request.Headers["webhook-id"]);
      Assert.Equal(clock.GetUtcNow().ToUnixTimeSeconds().ToString(), context.Request.Headers["webhook-timestamp"]);
      using var body = new MemoryStream();
      await context.Request.Body.CopyToAsync(body);
      Assert.Equal(new byte[] { 0, 255, 13, 10, 65 }, body.ToArray());
      signatures.Add(context.Request.Headers["webhook-signature"].ToString());
      context.Response.StatusCode = 204;
    });
    await using var services = Services(receiver, clock);
    var outbound = services.GetRequiredService<IOutboundDelivery>();
    var message = new OutboundMessage(deliveryId, Guid.NewGuid(), receiver.Url, [0, 255, 13, 10, 65], "application/octet-stream", ControlledReceiver.SigningSecrets);
    Assert.Equal(204, (await outbound.Send(message, CancellationToken.None)).StatusCode);
    clock.Advance(TimeSpan.FromSeconds(17));
    Assert.Equal(204, (await outbound.Send(message, CancellationToken.None)).StatusCode);
    Assert.Equal("v1,zk0wIxDDuua+RLZii8WFJ9KbR7UW7DYsb+fq6zeVlsE=", signatures[0]);
    Assert.NotEqual(signatures[0], signatures[1]);
  }

  [Theory]
  [InlineData(null)]
  [InlineData(2)]
  public async Task DefaultAndConfiguredTimeoutBoundAReceiverThatNeverSendsHeaders(int? timeoutSeconds)
  {
    var clock = new FakeTimeProvider();
    var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    await using var receiver = await ControlledReceiver.Start(async context =>
    {
      entered.SetResult();
      await Task.Delay(Timeout.InfiniteTimeSpan, context.RequestAborted);
    });
    await using var services = Services(receiver, clock, timeoutSeconds);
    var outbound = services.GetRequiredService<IOutboundDelivery>();
    var sending = outbound.Send(new(Guid.NewGuid(), Guid.NewGuid(), receiver.Url, [1], "application/octet-stream", ControlledReceiver.SigningSecrets), CancellationToken.None);
    await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
    clock.Advance(TimeSpan.FromSeconds((timeoutSeconds ?? 10) - 1));
    Assert.False(sending.IsCompleted);
    clock.Advance(TimeSpan.FromSeconds(1));
    var response = await sending.WaitAsync(TimeSpan.FromSeconds(5));
    Assert.Equal("timeout", response.Error);
    Assert.Null(response.StatusCode);
    Assert.Empty(response.Excerpt);
  }

  [Theory]
  [InlineData(200, false, "Delivered")]
  [InlineData(400, false, "Failed")]
  [InlineData(200, true, "Delivered")]
  [InlineData(400, true, "Failed")]
  public async Task IncompleteDiagnosticBodyPreservesTerminalStatusAndPartialExcerpt(int statusCode, bool disconnect, string expected)
  {
    await using var receiver = await ControlledReceiver.Start(async context =>
    {
      context.Response.StatusCode = statusCode;
      context.Response.ContentLength = 100;
      await context.Response.WriteAsync("A");
      await context.Response.Body.FlushAsync();
      if (disconnect)
      {
        await Task.Delay(TimeSpan.FromMilliseconds(100), context.RequestAborted);
        context.Abort();
      }
      else await Task.Delay(Timeout.InfiniteTimeSpan, context.RequestAborted);
    });
    await using var services = Services(receiver, TimeProvider.System, 5);
    var delivery = new Delivery(Guid.NewGuid(), Guid.NewGuid(), TimeProvider.System.GetUtcNow());
    delivery.Start(TimeProvider.System, TimeSpan.FromMinutes(1));
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    var response = await services.GetRequiredService<IOutboundDelivery>().Send(
        new(delivery.Id, delivery.EventId, receiver.Url, [], "text/plain", ControlledReceiver.SigningSecrets), deadline.Token);
    Assert.Equal(statusCode, response.StatusCode);
    Assert.Equal(disconnect ? "response_network" : "response_timeout", response.Error);
    Assert.Equal(new byte[] { 65 }, response.Excerpt);
    delivery.Complete(TimeProvider.System, response.StatusCode, response.Error, response.Headers,
        response.Excerpt, response.RetryAfter, 0.5);
    Assert.Equal(expected, delivery.Status);
    Assert.Null(delivery.NextAttemptAt);
  }

  [Fact]
  public async Task RedirectsAreNotFollowedAndCookiesAreNotReused()
  {
    var received = 0;
    await using var receiver = await ControlledReceiver.Start(context =>
    {
      received++;
      Assert.False(context.Request.Headers.ContainsKey("Cookie"));
      context.Response.StatusCode = 302;
      context.Response.Headers.Location = "/webhook";
      context.Response.Headers.SetCookie = "credential=secret";
      return Task.CompletedTask;
    });
    await using var services = Services(receiver, new FakeTimeProvider());
    var outbound = services.GetRequiredService<IOutboundDelivery>();
    for (var index = 0; index < 2; index++)
    {
      var response = await outbound.Send(new(Guid.NewGuid(), Guid.NewGuid(), receiver.Url, [], "text/plain", ControlledReceiver.SigningSecrets), CancellationToken.None);
      Assert.Equal(302, response.StatusCode);
      Assert.Empty(response.Headers);
    }
    Assert.Equal(2, received);
  }

  [Fact]
  public async Task ConnectionFailureIsNormalizedWithoutLeakingExceptionDetails()
  {
    await using var receiver = await ControlledReceiver.Start(context =>
    {
      context.Abort();
      return Task.CompletedTask;
    });
    await using var services = Services(receiver, new FakeTimeProvider());
    var response = await services.GetRequiredService<IOutboundDelivery>().Send(
        new(Guid.NewGuid(), Guid.NewGuid(), receiver.Url, [], "text/plain", ControlledReceiver.SigningSecrets), CancellationToken.None);
    Assert.Equal("network", response.Error);
    Assert.Null(response.StatusCode);
    Assert.Empty(response.Excerpt);
  }

  private static ServiceProvider Services(ControlledReceiver receiver, TimeProvider clock, int? timeoutSeconds = null)
  {
    var settings = new Dictionary<string, string?>
    {
      ["ConnectionStrings:Delivr"] = "Host=unused;Database=unused"
    };
    if (timeoutSeconds.HasValue) settings["Delivery:Timeout"] = TimeSpan.FromSeconds(timeoutSeconds.Value).ToString();
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
    var services = new ServiceCollection().AddLogging().AddInfrastructure(configuration);
    services.AddSingleton<ISecretProtector>(ControlledReceiver.SecretProtector);
    services.AddSingleton(clock);
    services.AddHttpClient<IOutboundDelivery, HttpOutboundDelivery>().ConfigurePrimaryHttpMessageHandler(receiver.Connect);
    return services.BuildServiceProvider();
  }
}
