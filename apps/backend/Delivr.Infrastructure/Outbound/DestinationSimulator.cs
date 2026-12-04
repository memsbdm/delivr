using System.Net;

namespace Delivr.Infrastructure.Outbound;

// Only persisted SimulatorMode selects this transport; a URL or ingress header never can.
internal sealed class DestinationSimulator(string mode) : HttpMessageHandler
{
  protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
  {
    if (mode == "timeout") await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
    var response = new HttpResponseMessage(mode switch
    {
      "200" => HttpStatusCode.OK,
      "400" => HttpStatusCode.BadRequest,
      "500" => HttpStatusCode.InternalServerError,
      "retry-after" => HttpStatusCode.TooManyRequests,
      _ => throw new InvalidOperationException("Unknown simulator mode.")
    })
    { Content = new StringContent("Fictional Destination Simulator response.") };
    if (mode == "retry-after") response.Headers.TryAddWithoutValidation("Retry-After", "30");
    return response;
  }
}
