# Architecture

The solution uses a small layered architecture with feature-oriented folders inside each layer.

```text
Delivr.Api ───────────────► Delivr.Application ─────► Delivr.Domain
     │                              ▲
     └────► Delivr.Infrastructure ─┘───────────────► Delivr.Domain

Delivr.UnitTests ────────► Delivr.Application + Delivr.Domain
Delivr.IntegrationTests ─► Delivr.Infrastructure
```

Dependencies point toward the domain. `Delivr.Domain` does not reference another project. `Delivr.Application` references the domain and declares the abstractions it needs. `Delivr.Infrastructure` implements those abstractions. `Delivr.Api` is the composition root and translates HTTP to and from application types.

## Delivr.Domain

Owns business concepts and invariants:

- entities in `Entities/`;
- value objects and their typed validation failures in `ValueObjects/`;
- behavior that must remain independent of HTTP, EF Core, configuration, and logging.

Value objects expose factories when construction can fail. Expected failures are values, currently expressed with `OneOf`, rather than exceptions. Entities use UUIDv7 identifiers. Timestamps are domain-visible properties but are populated by Infrastructure.

## Delivr.Application

Owns use cases and ports:

- feature slices in `Features/<Feature>/`;
- repository and service contracts in `Abstractions/`;
- commands, success results, expected error types, and handlers.

Handlers orchestrate domain objects and abstractions. They do not know HTTP status codes, cookies, EF Core, PostgreSQL, or concrete security implementations. Expected outcomes remain explicit in the return type. Cancellation tokens flow through every asynchronous boundary.

## Delivr.Infrastructure

Owns technical implementations:

- EF Core context, configurations, interceptors, repositories, and migrations in `Persistence/`;
- security implementations in `Security/`;
- dependency registration in `DependencyInjection.cs`.

Database constraints are the final authority for invariants such as uniqueness. Repositories translate expected constraint races into application-level outcomes where their contract requires it. `TimeProvider` is injected so timestamp behavior is deterministic in tests.

## Delivr.Api

Owns transport and composition:

- Minimal API slices in `Features/<Feature>/`;
- health checks and observability setup;
- authentication, authorization, and dependency registration in `Program.cs`.

An endpoint defines its request shape, creates an application command, invokes a handler, and exhaustively maps every typed result to an HTTP response. Business rules do not live in endpoints. Related endpoint maps are grouped behind one `Map<Feature>Endpoints()` extension.

## Tests

`Delivr.UnitTests` covers domain rules and application orchestration without external services. Small purpose-built fakes are acceptable for application ports when they make outcomes observable.

`Delivr.IntegrationTests` covers EF Core mappings, repository behavior, migrations, constraints, interceptors, and PostgreSQL-specific behavior against a disposable PostgreSQL container. Do not replace database integration tests with an in-memory fake or a different database engine.

## Cross-cutting conventions

- Expected business or validation failures are typed results; exceptions represent unexpected failures.
- HTTP validation responses use `Results.ValidationProblem`; other HTTP failures use `Results.Problem` when a problem-details body is appropriate.
- Do not expose passwords, hashes, connection strings, SQL parameters, or other secrets in logs or telemetry.
- OpenTelemetry export is optional and configured through `OpenTelemetry:OtlpEndpoint`.
- Record consequential architectural changes as ADRs; do not create ADRs for routine implementation details.
