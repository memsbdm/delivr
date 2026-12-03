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

Start PostgreSQL, restore packages and run the API:

```bash
docker compose up -d
dotnet restore
dotnet ef database update \
  --project Delivr.Infrastructure \
  --startup-project Delivr.Api
dotnet run --project Delivr.Api -- create-user
dotnet run --project Delivr.Api
```

`create-user` prompts for a full name, email, and password. It creates the User and their isolated Organization in one transaction. Never pass credentials as command-line arguments.

In a published container, use the same image with the CLI argument:

```bash
docker run --rm -it <delivr-image> create-user
```

ASP.NET Core stores its Data Protection key ring in PostgreSQL so seven-day sessions survive container replacement and remain valid across API replicas.

Destination signing secrets use the separately configured versioned AES-256 key ring. To rotate it, retain old entries under `SecretEncryption:Keys`, add a new 32-byte Base64 key, and change `SecretEncryption:ActiveKeyVersion`. Removing an old key makes records encrypted with that version unreadable.

The credentials in `compose.yml` are intended for local development only. Use a secret manager in production.

Outbound Deliveries use Standard Webhooks v1 signatures and connection-time SSRF
protection. See [outbound webhook security](../../docs/outbound-webhooks.md) for
the rotation API, activation prerequisites, and runnable receiver verification examples.

Health probes are available at:

- `/health/live` — the API process is running.
- `/health/ready` — the API can connect to PostgreSQL.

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
Deliveries are initially `Pending`; outbound processing, Attempts, and retries
belong to the next implementation slice (#8).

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
