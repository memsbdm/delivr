# Delivr.Api guidance

This project is the HTTP transport and composition root.

- Use the `endpoint-pattern` skill when creating or changing endpoints.
- Keep feature endpoints under `Features/<Feature>/` and expose one `Map<Feature>Endpoints()` aggregator.
- Delegate business rules to Application handlers; map typed outcomes exhaustively to HTTP responses here.
- Keep request DTOs transport-specific and never pass `HttpContext`, claims, cookies, or `IResult` into Application or Domain.
- Require authorization at route mapping time and avoid redirect responses for API authentication failures.
- Do not log credentials, cookies, tokens, connection strings, or request bodies containing secrets.
- Keep `Program.cs` focused on composition; move cohesive registration into extension methods.

Verify with `dotnet build Delivr.Api/Delivr.Api.csproj --no-restore`.
