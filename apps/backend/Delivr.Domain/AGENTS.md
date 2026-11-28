# Delivr.Domain guidance

This project owns business concepts and invariants.

- Use the `domain-model-pattern` skill for entities and value objects.
- Do not reference API, Application, Infrastructure, EF Core, configuration, logging, or dependency injection.
- Keep validation and normalization close to the value object that owns the invariant.
- Represent expected construction failures as typed values, not thrown exceptions.
- Do not add a package unless it directly supports domain modeling and does not couple the domain to an outer layer.
- Keep entities persistence-compatible without putting persistence behavior in them.

Verify with `dotnet build Delivr.Domain/Delivr.Domain.csproj --no-restore` and domain unit tests.
