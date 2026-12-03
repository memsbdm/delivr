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

## Delivery execution (issue #8)

`ProcessDeliveryHandler` processes one due Delivery, commits its Started Attempt before HTTP I/O,
then records the result and the domain-owned transition. Delivery retries are capped at eight
Attempts, with delays around 5 s, 30 s, 2 min, 10 min, 1 h, 4 h, and 12 h, each with ±20% jitter.
Valid `Retry-After` delta-seconds or HTTP dates override that delay, clamped to 1 s–24 h.
Responses in the 2xx range succeed; network errors, timeout, 408, 429, and 5xx retry. All other
responses fail, including redirects, which are never followed automatically.
Once HTTP response headers are received, their status remains authoritative even if reading the
diagnostic body times out or fails. Such failures are recorded as `response_timeout` or
`response_network`, with the partial excerpt, without turning a 2xx or permanent 4xx into a retry.

The optional sequential processor runs inside the API host when `Delivery:Enabled=true`
(`Delivery__Enabled=true` in environment variables). It is **disabled by default** until the
multi-worker queue and connection-time SSRF protection in issues #9 and #10 are available.
Use only one processor against controlled receivers in this intermediate slice. Processing
Deliveries interrupted by a crash or shutdown retain their unfinished Attempt; automatic recovery,
leases, and fencing are intentionally deferred to #9. Outbound signatures are deferred to #10.
The CLI `create-user` and OpenAPI generation do not start the processor.

`Delivery:Timeout` defaults to `00:00:10`, accepts positive durations up to five minutes, and covers
both HTTP headers and response body reads through `TimeProvider`. Requests preserve the exact Event
body and Content-Type and construct their own DelivR identifiers, timestamp, and User-Agent.
They do not copy ingress headers or reuse response cookies. Diagnostics retain at most 4096 body
bytes and only Content-Type, Retry-After, and X-Request-Id (at most 1024 characters each).
Response excerpts are sensitive, authenticated history data, never application logs.

## Cross-cutting conventions

- Expected business or validation failures are typed results; exceptions represent unexpected failures.
- HTTP validation responses use `Results.ValidationProblem`; other HTTP failures use `Results.Problem` when a problem-details body is appropriate.
- Do not expose passwords, hashes, connection strings, SQL parameters, or other secrets in logs or telemetry.
- OpenTelemetry export is optional and configured through `OpenTelemetry:OtlpEndpoint`.
- Record consequential architectural changes as ADRs; do not create ADRs for routine implementation details.
