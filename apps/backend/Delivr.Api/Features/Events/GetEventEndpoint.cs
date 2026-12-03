using Delivr.Application.Features.Events;

namespace Delivr.Api.Features.Events;

public static class GetEventEndpoint
{
  public static RouteHandlerBuilder MapGetEventEndpoint(this IEndpointRouteBuilder endpoints) =>
      endpoints.MapGet("/{eventId:guid}", Handle).WithName("GetEvent").Produces<EventDetailResponse>()
          .Produces(StatusCodes.Status401Unauthorized).Produces(StatusCodes.Status404NotFound);

  private static async Task<IResult> Handle(Guid eventId, GetEventHandler handler, CancellationToken cancellationToken)
  {
    var result = await handler.Handle(eventId, cancellationToken);
    return result.Match<IResult>(detail => Results.Ok(EventDetailResponse.From(detail)),
        _ => Results.NotFound(), _ => Results.Unauthorized());
  }
}
