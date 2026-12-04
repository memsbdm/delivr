using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Delivr.Application.Abstractions.Outbound;
using Delivr.Application.Abstractions.Security;
using Delivr.Domain.ValueObjects;
using Delivr.Infrastructure.Observability;
using Microsoft.Extensions.Options;

namespace Delivr.Infrastructure.Outbound;

public sealed class HttpOutboundDelivery(HttpClient client, IOptions<DeliveryOptions> options, TimeProvider clock,
    ISecretProtector protector) : IOutboundDelivery
{
  public async Task<DeliveryResponse> Send(OutboundMessage message, CancellationToken cancellationToken)
  {
    using var activity = OperationalTelemetry.Start("delivery.send");
    activity?.SetTag("delivery.id", message.DeliveryId);
    activity?.SetTag("event.id", message.EventId);
    cancellationToken.ThrowIfCancellationRequested();
    if (DestinationUrl.Create(message.Url).IsT1)
      return new(null, "destination_blocked", [], [], null);
    using var timeout = new CancellationTokenSource(options.Value.Timeout, clock);
    using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
    using var request = new HttpRequestMessage(HttpMethod.Post, message.Url);
    request.Content = new ByteArrayContent(message.Body);
    request.Content.Headers.TryAddWithoutValidation("Content-Type", message.ContentType);
    request.Headers.UserAgent.ParseAdd("DelivR/0.1");
    request.Headers.Add("DelivR-Delivery-Id", message.DeliveryId.ToString());
    request.Headers.Add("DelivR-Event-Id", message.EventId.ToString());
    var timestamp = clock.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
    request.Headers.Add("DelivR-Timestamp", timestamp);
    request.Headers.Add("webhook-id", message.DeliveryId.ToString());
    request.Headers.Add("webhook-timestamp", timestamp);
    if (message.SigningSecrets.Count == 0) throw new InvalidOperationException("A signing secret is required.");
    var prefix = Encoding.UTF8.GetBytes($"{message.DeliveryId}.{timestamp}.");
    var signatures = new List<string>();
    foreach (var secret in message.SigningSecrets)
    {
      var plaintext = protector.Unprotect(secret);
      var key = Convert.FromBase64String(plaintext["whsec_".Length..]);
      try
      {
        using var hmac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, key);
        hmac.AppendData(prefix);
        hmac.AppendData(message.Body);
        signatures.Add($"v1,{Convert.ToBase64String(hmac.GetHashAndReset())}");
      }
      finally
      {
        CryptographicOperations.ZeroMemory(key);
      }
    }
    request.Headers.Add("webhook-signature", string.Join(' ', signatures));
    int? statusCode = null;
    Dictionary<string, string> headers = [];
    string? retryAfter = null;
    var excerpt = new byte[4096];
    var length = 0;
    try
    {
      using var simulator = message.SimulatorMode is null ? null : new HttpMessageInvoker(new DestinationSimulator(message.SimulatorMode));
      using var response = simulator is null
          ? await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token)
          : await simulator.SendAsync(request, linked.Token);
      statusCode = (int)response.StatusCode;
      activity?.SetTag("http.response.status_code", statusCode);
      foreach (var name in new[] { "content-type", "retry-after", "x-request-id" })
      {
        if (!response.Headers.TryGetValues(name, out var values)
            && !response.Content.Headers.TryGetValues(name, out values)) continue;
        // Never retain cookies, credentials, arbitrary response headers, or unbounded diagnostics.
        var value = values.First();
        headers[name] = value[..Math.Min(value.Length, 1024)];
      }
      headers.TryGetValue("retry-after", out retryAfter);
      await using var stream = await response.Content.ReadAsStreamAsync(linked.Token);
      while (length < excerpt.Length)
      {
        var read = await stream.ReadAsync(excerpt.AsMemory(length), linked.Token);
        if (read == 0) break;
        length += read;
      }
      return new(statusCode, null, headers, excerpt[..length], retryAfter);
    }
    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
    {
      activity?.SetTag("error.type", "timeout");
      return new(statusCode, statusCode.HasValue ? "response_timeout" : "timeout", headers, excerpt[..length], retryAfter);
    }
    catch (HttpRequestException exception) when (exception.InnerException is BlockedDestinationException)
    {
      activity?.SetTag("error.type", "destination_blocked");
      return new(null, "destination_blocked", [], [], null);
    }
    catch (Exception exception) when (exception is HttpRequestException or IOException)
    {
      activity?.SetTag("error.type", "network");
      cancellationToken.ThrowIfCancellationRequested();
      return new(statusCode, statusCode.HasValue ? "response_network" : "network", headers, excerpt[..length], retryAfter);
    }
  }
}
