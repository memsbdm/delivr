using Delivr.Application.Features.Destinations;

namespace Delivr.Api.Features.Destinations;

public static class SetDestinationEnabledEndpoint
{
  public sealed record Request(bool Enabled);

  public static RouteHandlerBuilder MapSetDestinationEnabledEndpoint(this IEndpointRouteBuilder endpoints) =>
      endpoints.MapPut("/{destinationId:guid}/enabled", Handle)
          .WithName("SetDestinationEnabled")
          .Produces<DestinationResponse>()
          .ProducesProblem(StatusCodes.Status409Conflict)
          .Produces(StatusCodes.Status401Unauthorized)
          .Produces(StatusCodes.Status404NotFound);

  private static async Task<IResult> Handle(
      Guid projectId, Guid destinationId, Request body,
      SetDestinationEnabledHandler handler, CancellationToken cancellationToken)
  {
    var result = await handler.Handle(new SetDestinationEnabledCommand(projectId, destinationId, body.Enabled), cancellationToken);
    return result.Match<IResult>(
        destination => Results.Ok(DestinationResponse.From(destination)),
        _ => Results.NotFound(),
        _ => Results.Problem(statusCode: StatusCodes.Status409Conflict,
            title: "Destination is archived.", detail: "Archived destinations cannot be enabled."),
        _ => Results.Unauthorized());
  }
}
