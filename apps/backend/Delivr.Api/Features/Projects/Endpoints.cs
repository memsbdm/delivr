namespace Delivr.Api.Features.Projects;

public static class Endpoints
{
  public static RouteGroupBuilder MapProjectEndpoints(this IEndpointRouteBuilder endpoints)
  {
    var projects = endpoints.MapGroup("/projects")
        .WithTags("Projects")
        .RequireAuthorization("Private");

    projects.MapListProjectsEndpoint();
    projects.MapGetProjectEndpoint();
    projects.MapCreateProjectEndpoint();
    projects.MapRenameProjectEndpoint();
    projects.MapArchiveProjectEndpoint();
    return projects;
  }
}
