using Delivr.Application.Features.Deliveries;

namespace Delivr.Api.Features.Events;

public static class ReplayDeliveryEndpoint
{
  public sealed record Response(Guid Id, Guid ReplayedFromDeliveryId, string Status);

  public static RouteHandlerBuilder MapReplayDeliveryEndpoint(this IEndpointRouteBuilder endpoints) =>
      endpoints.MapPost("/{eventId:guid}/deliveries/{deliveryId:guid}/replay", Handle)
          .RequireAuthorization("Private")
          .WithName("ReplayDelivery").Produces<Response>(StatusCodes.Status201Created)
          .Produces(StatusCodes.Status401Unauthorized).Produces(StatusCodes.Status404NotFound);

  private static async Task<IResult> Handle(Guid eventId, Guid deliveryId,
      ReplayDeliveryHandler handler, CancellationToken cancellationToken)
  {
    var result = await handler.Handle(eventId, deliveryId, cancellationToken);
    return result.Match<IResult>(
        replay => Results.Created($"/api/events/{eventId}#delivery-{replay.Id}",
            new Response(replay.Id, replay.ReplayedFromDeliveryId!.Value, replay.Status)),
        _ => Results.NotFound(), _ => Results.Unauthorized());
  }
}
