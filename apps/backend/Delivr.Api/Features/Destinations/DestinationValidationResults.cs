using Delivr.Domain.ValueObjects;

namespace Delivr.Api.Features.Destinations;

internal static class DestinationValidationResults
{
  public static IResult From(InvalidDestinationName error) =>
      ValidationProblem("name", error.Message);

  public static IResult From(InvalidDestinationUrl error) =>
      ValidationProblem("url", error.Message);

  private static IResult ValidationProblem(string field, string message) =>
      Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
