# Delivr.IntegrationTests guidance

This project verifies infrastructure against real PostgreSQL behavior.

- Use the `test-pattern` skill when adding or reviewing tests.
- Use the shared Testcontainers PostgreSQL fixture; Docker is an intentional test dependency.
- Apply migrations in tests when migration compatibility is part of the behavior.
- Cover mappings, constraints, repository semantics, interceptors, and PostgreSQL-specific behavior here.
- Isolate test state explicitly and keep tests independent of execution order.
- Use `FakeTimeProvider` for timestamp assertions.

Verify with `dotnet test Delivr.IntegrationTests/Delivr.IntegrationTests.csproj --no-restore`.
