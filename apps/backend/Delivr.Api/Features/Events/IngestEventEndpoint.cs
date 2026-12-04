using Delivr.Application.Features.Events;

namespace Delivr.Api.Features.Events;

public static class IngestEventEndpoint
{
  public sealed record Response(Guid EventId, bool Duplicate);

  public static RouteHandlerBuilder MapIngestEventEndpoint(this IEndpointRouteBuilder endpoints) =>
      endpoints.MapPost("/ingress/{routingKey}", Handle).AllowAnonymous().WithTags("Ingress").WithName("IngestEvent")
          .Produces<Response>(StatusCodes.Status202Accepted).Produces(StatusCodes.Status404NotFound)
          .ProducesProblem(StatusCodes.Status413PayloadTooLarge).ProducesProblem(429).ProducesValidationProblem();

  private static async Task<IResult> Handle(string routingKey, HttpRequest request, IngestEventHandler handler, CancellationToken cancellationToken)
  {
    if (request.ContentLength > IngressLimits.MaxBodyBytes)
      return Results.Problem(statusCode: 413, title: "The body exceeds one mebibyte.");
    // Read at most the limit plus one byte, including requests without Content-Length.
    using var body = new MemoryStream();
    var buffer = new byte[8192];
    while (body.Length <= IngressLimits.MaxBodyBytes)
    {
      var read = await request.Body.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length,
          IngressLimits.MaxBodyBytes + 1 - (int)body.Length)), cancellationToken);
      if (read == 0) break;
      body.Write(buffer, 0, read);
    }
    if (body.Length > IngressLimits.MaxBodyBytes)
      return Results.Problem(statusCode: 413, title: "The body exceeds one mebibyte.");
    var command = new IngestEventCommand(routingKey, body.ToArray(), request.ContentType ?? "application/octet-stream",
        request.Headers.ToDictionary(header => header.Key, header => header.Value.ToString(), StringComparer.OrdinalIgnoreCase),
        request.Headers.TryGetValue("Idempotency-Key", out var key) ? key.ToString() : null,
        request.HttpContext.Connection.RemoteIpAddress?.MapToIPv6().ToString() ?? "unknown");
    var result = await handler.Handle(command, cancellationToken);
    return result.Match<IResult>(
        accepted => Results.Accepted(value: new Response(accepted.EventId, accepted.Duplicate)),
        _ => Results.NotFound(),
        invalid => Results.ValidationProblem(new Dictionary<string, string[]> { ["event"] = [invalid.Message] }),
        _ => Results.Problem(statusCode: 429, title: "Demo quota or rate limit reached (100 Events, 10/minute per session, 30/minute per IP)."));
  }
}
