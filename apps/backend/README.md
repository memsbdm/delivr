# .NET Delivr

Minimal .NET 10 API using ASP.NET Core Minimal APIs, Entity Framework Core and PostgreSQL 18.

## Getting started

Store the development connection string outside the repository:

```bash
dotnet user-secrets set \
  "ConnectionStrings:Delivr" \
  "Host=localhost;Port=5432;Database=delivr;Username=delivr;Password=delivr-dev-password" \
  --project Delivr.Api

dotnet user-secrets set \
  "SecretEncryption:ActiveKeyVersion" \
  "v1" \
  --project Delivr.Api
dotnet user-secrets set \
  "SecretEncryption:Keys:v1" \
  "$(openssl rand -base64 32)" \
  --project Delivr.Api
```

From `apps/backend`, start the local dependencies, apply migrations explicitly,
provision an Owner and run the API:

```bash
docker compose up -d
dotnet restore
dotnet run --project Delivr.Api -- migrate
dotnet run --project Delivr.Api -- create-user
dotnet run --project Delivr.Api
```

`create-user` prompts for a full name, email, and password. It creates the User and their isolated Organization in one transaction. Never pass credentials as command-line arguments.

Run the worker in another terminal using the same project and configuration:

```bash
dotnet run --project Delivr.Api --no-launch-profile -- --Runtime:Role=Worker --urls http://localhost:5283
```

`Runtime:Role` accepts exactly `Api` (the default) or `Worker`; other values fail
startup. Environment variables use `Runtime__Role`. The API serves ingress,
management and SignalR, but never processes Deliveries or retention, even with
`Delivery:Enabled=true`. The worker serves **only** health probes and runs retention
even when Demo and Delivery are disabled. Enable `Delivery:Enabled` explicitly on
workers, with the shared encryption keys, to process queued Deliveries. A live demo
also requires `Demo:Enabled=true` on API replicas. Both switches remain false by default.

### Same-image Compose workflow

From the repository root:

```bash
docker compose build api
docker compose up -d database
docker compose run --rm migrate
docker compose run --rm create-user
docker compose --profile backend up -d
```

The `backend` profile starts separate API and worker containers from the same
`delivr-backend:local` image. Only API port 8080 is published; worker health is
available inside the container network. The `tools` profile contains one-shot
commands: run them individually, not with `up`. Bare `docker compose up -d` keeps
the dependency-only workflow (PostgreSQL, Mailpit and Aspire); Redis is not used.
To enable Delivery or Demo in containers, supply a local Compose override containing
the switches and externally managed encryption key configuration. Do not commit keys.

PostgreSQL 18 stores data under `/var/lib/postgresql/18/docker`; Compose now mounts
the parent directory so data survives container recreation. Back up an existing
development database before recreating it: the previous `/var/lib/postgresql/data`
mount did not cover PostgreSQL 18's actual data directory. This change does not
move existing data or remove old volumes automatically.

Published images also accept `migrate` and `create-user` as their only argument;
provide `ConnectionStrings__Delivr` through the deployment's secret store. Both
commands exit without starting HTTP or background services, regardless of runtime
role. `migrate` exits 0 on success (including an already-current database) and 1
on failure. It applies migrations; it does not generate them. Neither API nor
worker startup applies migrations. Stop incompatible old processors, execute the
one-shot migration successfully, then roll out API and workers. Do not make every
replica execute it as part of its startup command.

ASP.NET Core stores its Data Protection key ring in PostgreSQL so seven-day sessions survive container replacement and remain valid across API replicas.

Destination signing secrets use the separately configured versioned AES-256 key ring. To rotate it, retain old entries under `SecretEncryption:Keys`, add a new 32-byte Base64 key, and change `SecretEncryption:ActiveKeyVersion`. Removing an old key makes records encrypted with that version unreadable.

The credentials in `compose.yml` are intended for local development only. Use a secret manager in production.

Outbound Deliveries use Standard Webhooks v1 signatures and connection-time SSRF
protection. See [outbound webhook security](../../docs/outbound-webhooks.md) for
the rotation API, activation prerequisites, and runnable receiver verification examples.

Health probes are available in both runtime roles:

- `/health/live` — the process is running; independent of database availability.
- `/health/ready` — the process can connect to PostgreSQL (503 otherwise).

Readiness is a connectivity check, not proof that migrations or Delivery processing
are enabled. Run migrations before rollout and monitor worker outcomes and queue
depth. Keep worker probes on an internal network; do not route public ingress to
the worker. `SIGTERM` uses the .NET host's graceful shutdown: API requests drain,
listeners stop and workers cancel new claims and in-flight I/O. An interrupted
Attempt remains unfinished until lease expiry, when another worker records it
Abandoned and applies the existing retry budget. It is not reported as successful
or immediately retransmitted. The host's default shutdown budget is 30 seconds;
Compose allows 40 seconds before killing it. Delivery remains at-least-once and
unordered, including across shutdowns.

## Event ingress and history

Send a raw body to the URL shown on a Source (`POST /ingress/{routingKey}`). The
body may be JSON, text, or binary and is limited to 1 MiB, including streamed
requests without a Content-Length. Content-Type is preserved (or defaults to
`application/octet-stream` when absent). DelivR retains only `User-Agent`,
`X-Event-Type`, and `X-Request-Id`; credentials, cookies, and provider signatures
are not retained or forwarded. The total request header bounds default to 32
headers and 16 KiB of UTF-8 header names and values, configurable through
`Ingress:MaxHeaderCount` and `Ingress:MaxHeaderBytes`. Content-Type is bounded to
256 characters.

An optional `Idempotency-Key` contains 1–256 UTF-8 bytes without control characters.
It is unique within its Source for the retained Event's lifetime. Reusing it
returns the original Event, even if the new body differs. Requests without it
always create a new Event. `202 Accepted` with `{ eventId, duplicate }` means the
Event and every routed Delivery have committed in one PostgreSQL transaction.
Only active routed Destinations are snapshotted; an Event with none is still
accepted. Unknown, disabled, archived, expired, and revoked Source keys return
the same empty `404`. The routing URL is a secret, not a claim that the original
producer's signature was verified.

The authenticated `GET /api/events` endpoint supports `projectId`, `sourceId`,
`destinationId`, `status`, `from` (inclusive), `until` (exclusive), `limit`
(1–100, default 25), and an opaque `cursor`. Periods use UTC instants. Destination
and status filters apply to the same Delivery. Pages sort by reception time and
Event ID descending. Use `nextCursor` for the next page; new Events do not shift
an already issued cursor. `GET /api/events/{eventId}` returns exact bytes as
Base64, safe headers, and the snapshotted Deliveries. Every read is scoped to the
current persisted Organization, including archived configuration.

The console's **Events** link opens this history through the generated Angular
Query client. Detail offers raw UTF-8, formatted JSON when parsing succeeds, and
exact Base64 bytes for binary content. Formatting never modifies stored data.
Deliveries are initially `Pending`; enabled workers process them asynchronously,
record Attempts, and apply the bounded retry policy.

## Tests

`Delivr.UnitTests` has no external dependencies. `Delivr.IntegrationTests` starts a disposable PostgreSQL 18 container and requires Docker.

```bash
dotnet test
```

## Git hooks

Install [Lefthook](https://lefthook.dev/install/) on your machine, then install the repository hooks once after cloning:

```bash
lefthook install
```

The pre-commit hook formats code and stages its fixes. The pre-push hook runs all tests and therefore requires Docker for the integration-test PostgreSQL container.
