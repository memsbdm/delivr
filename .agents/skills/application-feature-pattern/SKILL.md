---
name: application-feature-pattern
description: Create or change DelivR Application commands, handlers, typed outcomes, repository ports, or handler dependency registration.
---

# DelivR application feature pattern

Model each use case as a command and handler under `Features/<Feature>/`. Put each handler in its own file. Keep feature-shared expected errors in `Errors.cs`; validation errors owned by domain values remain in Domain. Handlers validate domain values, orchestrate ports, and return explicit expected outcomes.

## Typed outcomes

- Return the useful success value directly in `OneOf`, such as `User`. A `CreateUserSuccess(User User)`-style wrapper is noise.
- Add a named success record only when success carries multiple use-case-specific values or semantics that the underlying domain value cannot express.
- Keep expected validation and conflict outcomes typed; reserve exceptions for unexpected failures.

## Ports

- Prefer one cohesive repository port over a one-method interface backed by the same repository. Put an atomic operation such as `TryCreate(Organization, User, ...)` on `IUserRepository` when `UserRepository` owns that transaction.
- Split a port only when it represents an independently useful capability, has a different lifecycle, or can realistically have a different adapter.
- Application handlers never depend on HTTP, console, EF Core, or cookie types.

## Registration

Register handlers explicitly in `Delivr.Application.DependencyInjection.AddApplication()`. `Program.cs` calls `AddApplication()` once; do not add one `AddScoped<Handler>()` line per feature there and do not introduce assembly scanning for this small codebase.

Completion: success types carry real information, ports expose cohesive capabilities, and every handler is reachable through `AddApplication()`.
