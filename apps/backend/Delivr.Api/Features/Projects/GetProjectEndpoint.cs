using Delivr.Application.Features.Projects;

namespace Delivr.Api.Features.Projects;

public static class GetProjectEndpoint
{
  public static RouteHandlerBuilder MapGetProjectEndpoint(this IEndpointRouteBuilder endpoints)
  {
    return endpoints.MapGet("/{projectId:guid}", Handle)
        .WithName("GetProject")
        .Produces<ProjectResponse>()
        .Produces(StatusCodes.Status404NotFound)
        .Produces(StatusCodes.Status401Unauthorized);
  }

  private static async Task<IResult> Handle(
      Guid projectId,
      GetProjectHandler handler,
      CancellationToken cancellationToken)
  {
    var result = await handler.Handle(projectId, cancellationToken);
    return result.Match<IResult>(
        project => Results.Ok(ProjectResponse.From(project)),
        _ => Results.NotFound(),
        _ => Results.Unauthorized());
  }
}
