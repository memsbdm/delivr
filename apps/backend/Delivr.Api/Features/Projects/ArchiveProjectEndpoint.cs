using Delivr.Application.Features.Projects;
namespace Delivr.Api.Features.Projects;

public static class ArchiveProjectEndpoint
{
  public static RouteHandlerBuilder MapArchiveProjectEndpoint(this IEndpointRouteBuilder endpoints)
  {
    return endpoints.MapPost("/{projectId:guid}/archive", Handle)
        .WithName("ArchiveProject")
        .Produces<ProjectResponse>()
        .Produces(StatusCodes.Status404NotFound)
        .Produces(StatusCodes.Status401Unauthorized);
  }

  private static async Task<IResult> Handle(
      Guid projectId,
      ArchiveProjectHandler handler,
      CancellationToken cancellationToken)
  {
    var result = await handler.Handle(projectId, cancellationToken);
    return result.Match<IResult>(
        project => Results.Ok(ProjectResponse.From(project)),
        _ => Results.NotFound(),
        _ => Results.Unauthorized());
  }
}
