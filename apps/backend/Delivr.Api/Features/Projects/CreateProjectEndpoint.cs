using Delivr.Application.Features.Projects;
using Delivr.Domain.ValueObjects;
using Microsoft.AspNetCore.Mvc;

namespace Delivr.Api.Features.Projects;

public static class CreateProjectEndpoint
{
  public sealed record Request(string? Name);

  public static RouteHandlerBuilder MapCreateProjectEndpoint(this IEndpointRouteBuilder endpoints)
  {
    return endpoints.MapPost("/", Handle)
        .WithName("CreateProject")
        .Produces<ProjectResponse>(StatusCodes.Status201Created)
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status409Conflict)
        .Produces(StatusCodes.Status401Unauthorized);
  }

  private static async Task<IResult> Handle(
      Request request,
      CreateProjectHandler handler,
      CancellationToken cancellationToken)
  {
    var result = await handler.Handle(request.Name, cancellationToken);
    return result.Match<IResult>(
        project => Results.Created($"/api/projects/{project.Id}", ProjectResponse.From(project)),
        (InvalidProjectName error) => Results.ValidationProblem(
            new Dictionary<string, string[]> { ["name"] = [error.Message] }),
        _ => Results.Conflict(new ProblemDetails
        {
          Title = "Project name already exists.",
          Detail = "A project with this name already exists.",
          Status = StatusCodes.Status409Conflict,
        }),
        _ => Results.Unauthorized());
  }
}
