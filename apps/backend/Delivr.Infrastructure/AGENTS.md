# Delivr.Infrastructure guidance

This project implements Application ports with technical details.

- Use the `persistence-pattern` skill for EF Core, PostgreSQL, repositories, and migrations.
- Keep EF Core code under `Persistence/`, concrete security code under `Security/`, and registrations in `DependencyInjection.cs`.
- Keep entity mapping in `IEntityTypeConfiguration<T>` classes rather than growing `AppDbContext.OnModelCreating`.
- Use injected `TimeProvider`; do not call the current clock directly in persistence behavior.
- Propagate cancellation tokens to EF Core calls.
- Generate migrations with the documented CLI command and commit the migration, designer, and snapshot together.
- Never put development credentials into tracked production settings.

Verify with `dotnet build Delivr.Infrastructure/Delivr.Infrastructure.csproj --no-restore` and integration tests for persistence changes.
