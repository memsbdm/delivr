# Delivr.UnitTests guidance

This project contains fast tests without external services.

- Use the `test-pattern` skill when adding or reviewing tests.
- Test domain invariants and Application handler decisions here.
- Prefer observable outcomes over implementation details.
- Use small purpose-built fakes for Application ports; do not fake EF Core to claim repository coverage.
- Keep tests deterministic and use controlled time when behavior depends on the clock.
- Name tests after behavior and expected outcome.

Verify with `dotnet test Delivr.UnitTests/Delivr.UnitTests.csproj --no-restore`.
