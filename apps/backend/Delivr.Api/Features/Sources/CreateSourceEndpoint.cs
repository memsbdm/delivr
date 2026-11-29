using Delivr.Application.Features.Sources;
using Delivr.Domain.ValueObjects;

namespace Delivr.Api.Features.Sources;

public static class CreateSourceEndpoint
{
  public sealed record Request(string? Name);

  public static RouteHandlerBuilder MapCreateSourceEndpoint(this IEndpointRouteBuilder endpoints) =>
      endpoints.MapPost("/", Handle)
          .WithName("CreateSource")
          .Produces<SourceResponse>(StatusCodes.Status201Created)
          .ProducesValidationProblem()
          .Produces(StatusCodes.Status401Unauthorized)
          .Produces(StatusCodes.Status404NotFound);

  private static async Task<IResult> Handle(
      Guid projectId, Request body, HttpRequest request,
      CreateSourceHandler handler, CancellationToken cancellationToken)
  {
    var result = await handler.Handle(projectId, body.Name, cancellationToken);
    return result.Match<IResult>(
        source => Results.Created($"/api/projects/{projectId}/sources/{source.Id}", SourceResponse.From(source, request)),
        (InvalidSourceName error) => Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = [error.Message] }),
        _ => Results.NotFound(),
        _ => Results.Unauthorized());
  }
}
