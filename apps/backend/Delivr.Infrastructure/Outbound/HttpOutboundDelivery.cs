using Delivr.Application.Abstractions.Outbound;
using Microsoft.Extensions.Options;

namespace Delivr.Infrastructure.Outbound;

public sealed class HttpOutboundDelivery(HttpClient client, IOptions<DeliveryOptions> options, TimeProvider clock) : IOutboundDelivery
{
  public async Task<DeliveryResponse> Send(OutboundMessage message, CancellationToken cancellationToken)
  {
    using var timeout = new CancellationTokenSource(options.Value.Timeout, clock);
    using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
    using var request = new HttpRequestMessage(HttpMethod.Post, message.Url);
    request.Content = new ByteArrayContent(message.Body);
    request.Content.Headers.TryAddWithoutValidation("Content-Type", message.ContentType);
    request.Headers.UserAgent.ParseAdd("DelivR/0.1");
    request.Headers.Add("DelivR-Delivery-Id", message.DeliveryId.ToString());
    request.Headers.Add("DelivR-Event-Id", message.EventId.ToString());
    request.Headers.Add("DelivR-Timestamp", clock.GetUtcNow().ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture));
    int? statusCode = null;
    Dictionary<string, string> headers = [];
    string? retryAfter = null;
    var excerpt = new byte[4096];
    var length = 0;
    try
    {
      using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token);
      statusCode = (int)response.StatusCode;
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
      return new(statusCode, statusCode.HasValue ? "response_timeout" : "timeout", headers, excerpt[..length], retryAfter);
    }
    catch (Exception exception) when (exception is HttpRequestException or IOException)
    {
      cancellationToken.ThrowIfCancellationRequested();
      return new(statusCode, statusCode.HasValue ? "response_network" : "network", headers, excerpt[..length], retryAfter);
    }
  }
}
