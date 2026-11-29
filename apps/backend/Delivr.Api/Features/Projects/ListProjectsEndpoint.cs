using Delivr.Application.Features.Projects;

namespace Delivr.Api.Features.Projects;

public static class ListProjectsEndpoint
{
  public static RouteHandlerBuilder MapListProjectsEndpoint(this IEndpointRouteBuilder endpoints)
  {
    return endpoints.MapGet("/", Handle)
        .WithName("ListProjects")
        .Produces<IReadOnlyList<ProjectResponse>>()
        .Produces(StatusCodes.Status401Unauthorized);
  }

  private static async Task<IResult> Handle(
      ListProjectsHandler handler,
      CancellationToken cancellationToken,
      bool includeArchived = false)
  {
    var result = await handler.Handle(includeArchived, cancellationToken);
    return result.Match<IResult>(
        projects => Results.Ok(projects.Select(ProjectResponse.From).ToArray()),
        _ => Results.Unauthorized());
  }
}
