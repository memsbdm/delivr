using Delivr.Application.Features.Projects;
using Delivr.Domain.ValueObjects;
using Microsoft.AspNetCore.Mvc;

namespace Delivr.Api.Features.Projects;

public static class RenameProjectEndpoint
{
  public sealed record Request(string? Name);

  public static RouteHandlerBuilder MapRenameProjectEndpoint(this IEndpointRouteBuilder endpoints)
  {
    return endpoints.MapPut("/{projectId:guid}", Handle)
        .WithName("RenameProject")
        .Produces<ProjectResponse>()
        .ProducesValidationProblem()
        .Produces(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .Produces(StatusCodes.Status401Unauthorized);
  }

  private static async Task<IResult> Handle(
      Guid projectId,
      Request request,
      RenameProjectHandler handler,
      CancellationToken cancellationToken)
  {
    var result = await handler.Handle(projectId, request.Name, cancellationToken);
    return result.Match<IResult>(
        project => Results.Ok(ProjectResponse.From(project)),
        (InvalidProjectName error) => Results.ValidationProblem(
            new Dictionary<string, string[]> { ["name"] = [error.Message] }),
        _ => Results.NotFound(),
        _ => Conflict("Project name already exists.", "A project with this name already exists."),
        _ => Conflict("Project is archived.", "Archived projects cannot be renamed."),
        _ => Results.Unauthorized());
  }

  private static IResult Conflict(string title, string detail) => Results.Conflict(new ProblemDetails
  {
    Title = title,
    Detail = detail,
    Status = StatusCodes.Status409Conflict,
  });
}
