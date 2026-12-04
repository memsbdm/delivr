namespace Delivr.Api.Features.Events;

public static class Endpoints
{
  public static RouteGroupBuilder MapEventEndpoints(this IEndpointRouteBuilder endpoints)
  {
    var events = endpoints.MapGroup("/events").WithTags("Events").RequireAuthorization();
    events.MapListEventsEndpoint();
    events.MapGetEventStatisticsEndpoint();
    events.MapGetEventEndpoint();
    events.MapReplayDeliveryEndpoint();
    return events;
  }
}
