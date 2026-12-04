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

## Delivery execution (issues #8–#9)

`ProcessDeliveryHandler` processes one due Delivery, commits its Started Attempt before HTTP I/O,
then records the result and the domain-owned transition. Delivery retries are capped at eight
Attempts, with delays around 5 s, 30 s, 2 min, 10 min, 1 h, 4 h, and 12 h, each with ±20% jitter.
Valid `Retry-After` delta-seconds or HTTP dates override that delay, clamped to 1 s–24 h.
Responses in the 2xx range succeed; network errors, timeout, 408, 429, and 5xx retry. All other
responses fail, including redirects, which are never followed automatically.
Once HTTP response headers are received, their status remains authoritative even if reading the
diagnostic body times out or fails. Such failures are recorded as `response_timeout` or
`response_network`, with the partial excerpt, without turning a 2xx or permanent 4xx into a retry.

The optional processor runs only in the `Runtime:Role=Worker` host when `Delivery:Enabled=true`
(`Delivery__Enabled=true` in environment variables). It remains **disabled by default** and
requires the shared signing-secret encryption keys before activation. Outbound requests use
Standard Webhooks v1 signatures and connection-time SSRF protection, including fresh DNS
validation and IP-pinned sockets on every Attempt; redirects are never followed. See
[outbound webhook security](outbound-webhooks.md) for rotation and receiver verification.
Multiple worker replicas can safely share the queue.
The CLI `create-user` and OpenAPI generation do not start the processor.

Each processing lane claims one due Delivery with `FOR UPDATE SKIP LOCKED`, persists its
Started Attempt, unique lease token, and expiration, and commits before HTTP I/O. Short Destination
row locks serialize capacity checks across replicas; a fresh READ COMMITTED count after acquiring
that lock prevents snapshot races. Saturated or locked Destinations do not block other receivers.
Completion locks and verifies the current, unexpired token before persisting the domain transition
and Attempt together. Late results are discarded without changing history.

Before claiming, workers recover at most 32 expired leases using `SKIP LOCKED`, including legacy
#8 Processing rows without a lease and work whose Destination was subsequently archived. Recovery
marks the unfinished Attempt `Abandoned` (`lease_expired`), consumes its attempt budget, and
schedules the normal jittered retry from recovery time, or fails after the eighth Attempt.
It does not immediately retransmit or reset history. At-least-once and unordered delivery still
apply: the receiver may have acted before the previous worker crashed.

Deployment-wide `Delivery` settings (use `__` instead of `:` for environment variables):

| Setting | Default | Scope |
| --- | --- | --- |
| `MaxConcurrency` | `8` | Maximum simultaneous calls per worker process |
| `MaxConcurrencyPerDestination` | `2` | Maximum live leases per Destination across all workers |
| `LeaseDuration` | `00:01:00` | Lease lifetime; must exceed `Timeout` |

Both concurrency limits must be positive, and all replicas must use the same Destination limit.
Leases are not renewed: HTTP is bounded by the shorter timeout. A suspended or partitioned worker
can still cause a duplicate after lease expiry; fencing protects durable results, not remote effects.
During upgrade from #8, stop the old processor before migrating and starting the new workers:
the old implementation does not honor lease tokens. API and worker roles are now separate.

`Delivery:Timeout` defaults to `00:00:10`, accepts positive durations up to five minutes, and covers
both HTTP headers and response body reads through `TimeProvider`. Requests preserve the exact Event
body and Content-Type and construct their own DelivR identifiers, timestamp, and User-Agent.
They do not copy ingress headers or reuse response cookies. Diagnostics retain at most 4096 body
bytes and only Content-Type, Retry-After, and X-Request-Id (at most 1024 characters each).
Response excerpts are sensitive, authenticated history data, never application logs.

## Configuration lifecycle (issue #11)

`PUT /api/projects/{projectId}/destinations/{destinationId}/enabled` accepts `{ "enabled": false }`
to stop new fan-out and pause Pending or Retrying Deliveries atomically. Setting it to `true`
resumes those same Deliveries as Pending (no Attempts yet) or Retrying, preserving Attempts and
their original `NextAttemptAt`; reactivation never bypasses a future retry deadline.
Archived Destinations cannot be reactivated (`409`), and foreign or unavailable configurations
return `404` without revealing ownership.

Ingestion holds shared Destination row locks through its Event/fan-out commit. Deactivation,
archival, claim, completion, and lease recovery use Destination-before-Delivery lock ordering.
Whichever transaction wins establishes the boundary: an earlier fan-out is included in the pause,
and a later fan-out creates no Delivery for that Destination. No lock spans outbound HTTP.
Already Processing Attempts may finish normally; retryable or abandoned Attempts become Paused
when the Destination is inactive, while Delivered and Failed remain terminal.

Project and Source archival reject future ingress without deleting retained Events or Deliveries;
already accepted work is not cancelled by Source archival. Destination archival also pauses its
queued work permanently. Owners can still deactivate or archive a Destination after archiving its
Project, so retained queued traffic can always be stopped. Active configuration lists omit archives, while `includeArchived=true`
and authenticated Event history retain names, payloads, Deliveries, and Attempts within the same
Organization authorization boundary. No schema migration is required for these lifecycle changes.

## Delivery Replay (issue #12)

`POST /api/events/{eventId}/deliveries/{deliveryId}/replay` creates a new Delivery for the same
immutable Event and Destination, returning `201` with its identifier, status, and immediate parent
`ReplayedFromDeliveryId`. Any retained Delivery can be replayed, including successful, exhausted,
processing, paused, and previously replayed Deliveries. The original state and every Attempt remain
unchanged. Each Replay has a new identifier, no lease or Attempts, and its own eight-Attempt budget.
The Event detail response and Angular view expose the lineage and link back to the parent Delivery.

Authorization resolves the current persisted Organization and scopes both Event and Delivery;
foreign or mismatched identifiers return `404`. Replay locks the Destination until insertion commits,
using the same lock order as lifecycle changes. An inactive or archived Destination produces a Paused
Replay; reactivation resumes it normally, while archival keeps it paused. Route changes and Source
or Project archival do not rewrite accepted delivery decisions. Replaying a successful Delivery can
repeat effects at the receiver under a new Delivery identifier; at-least-once, unordered semantics
still apply.

Apply the additive `AddDeliveryReplay` migration explicitly before rolling out this version. Existing
Deliveries receive a null parent identifier. The self-reference prevents dangling lineage without
cascading a single Delivery deletion into its Replays; deleting the Event can still remove its entire
history. This change does not enable the processor or apply any production migration automatically.

## History invalidation (issue #13)

`/api/realtime` is a same-origin, cookie-authenticated SignalR hub. `Subscribe` accepts no tenant
identifier: it resolves the User's current persisted Organization through the same authorization
seam as management HTTP requests. Browser origins must match the request host. Connections close
when the authentication ticket expires. Demo Session authentication remains in #15; anonymous
clients cannot subscribe to private groups.

Ingestion, Replay, claim, fenced completion, and lease recovery enqueue an Organization/Event hint
with PostgreSQL `pg_notify` inside their existing transaction. Destination lifecycle changes enqueue
one Organization-wide hint so bulk pauses never exceed the PostgreSQL payload bound. Duplicate
ingress, failed transactions, empty claims, and rejected stale completions publish no changes.
PostgreSQL delivers only after commit. Hints contain no payload, headers, secrets, response excerpts,
or authoritative status values.

Each API instance maintains one dedicated `LISTEN delivr_history` database session and forwards to
its local SignalR groups. This works across API/worker processes without a Redis backplane;
only the API role registers this listener. The database connection must
support session-level LISTEN (direct PostgreSQL or session pooling, not transaction pooling).
It retries outages every five seconds, detects broken idle connections with a 15-second keepalive,
and sends a data-free resynchronization request after reconnecting. A bounded 256-hint buffer falls
back to full HTTP resynchronization on overflow. This is not a durable event stream or delivery queue.

Angular starts the connection only for an authenticated User and stops it on sign-out. Hints invalidate
the generated Angular Query history keys and affected Event detail key; Organization-wide hints
invalidate all retained Event detail queries. Successful initial connections and reconnects first
invoke `Subscribe`, then invalidate through the same HTTP queries to recover missed hints. Both
failed starts and later disconnects retry every five seconds. No SignalR message is written into the
server-state cache. Invalidation first cancels matching reads, including first loads without cached
data, so a pre-commit response cannot satisfy a post-commit refresh. Future statistics queries (#14)
must join this invalidation boundary.

No schema migration is added, no production migration or deployment is performed, and the Delivery
processor remains disabled by default. API and repository integration tests use real PostgreSQL and
SignalR clients to cover authentication, persisted authorization, two-Organization/two-API isolation,
commit/rollback ordering, Attempt transitions, pause/resume, lease recovery, and both connection
resynchronization paths.

## Operational statistics (issue #14)

`GET /api/events/statistics` and Angular `/statistics` expose retained operational history through
the same persisted Organization authorization boundary as Event history. Optional `projectId`,
`sourceId`, `destinationId`, `status`, `from`, and `until` filters are applied in PostgreSQL.
The period selects Event reception instants, inclusive `from` and exclusive `until`; offsets are
normalized to UTC and omitted boundaries include all retained history. Archived configuration
remains visible. Destination and status must match the same Delivery, including Paused.

Event volume counts distinct matching Events, including zero-route Events when no Delivery filter
is selected. Delivery counts and the six-status distribution include Replays independently.
Success rate is Delivered / (Delivered + Failed), null without terminal Deliveries. Attempt count
includes every started transmission, including unfinished and abandoned Attempts; p50/p95 use
PostgreSQL continuous percentiles over recorded Attempt durations, null without samples.
Queue depth is the current Pending + Retrying count within the selected Event cohort and Delivery
filters, including scheduled future retries, excluding Processing and Paused work. These definitions
are also shown in the dashboard so filtering does not silently change their interpretation.

One parameterized SQL statement shares an MVCC snapshot across the aggregates and reads only
identifiers, status, and duration, never retained bodies or response excerpts. It uses the existing
Organization/Project, Source, Event reception, Delivery Event/Destination/status, and Attempt
Delivery indexes; no aggregate table or schema migration is introduced. Statistics query keys join
the existing cancel-before-invalidate SignalR boundary on changes, initial subscription, and
reconnection. The API remains authoritative. No deployment or production migration is performed,
and the processor remains disabled by default.

## Public Demo Sessions (issue #15)

Angular `/playground` provisions an isolated, fictional Project, Source, Route, and Destination
Simulator through `POST /api/demo/session`. Returning visitors resume the same session without
extending its absolute 24-hour expiry. A protected HttpOnly, SameSite=Lax cookie contains only
the random session identity; Secure is required outside development. No User is created.
HTTP history/statistics and SignalR resolve the persisted, unexpired Demo Session Organization.
Private configuration and Replay APIs require a private User claim, so demo visitors cannot
create arbitrary Destinations, fan out work, rotate credentials, or bypass quotas through Replay.
Demo mutations reject cross-origin browser requests and never replace a private User session.

`Demo:Enabled` defaults to false. Enable it explicitly alongside signing-secret encryption keys
and `Delivery:Enabled=true` to run the live scenario. Setting it false stops provisioning, reset,
simulator changes, and demo ingress, including curl against an existing Source URL. Private ingress
is unaffected. As an emergency isolation measure it also denies demo history reads and new realtime
subscriptions; cleanup and already queued processing continue. All API replicas must share this configuration. Reloadable configuration providers
apply the switch live; environment changes require restarting the processes.

The real `/ingress/{routingKey}` persists Events and fan-out through the ordinary queue transaction.
PostgreSQL serializes each Demo Session's quota decisions with reset and expiry. At most 100 Events
are accepted; idempotent duplicates consume no Event quota but still count against request rates.
Shared PostgreSQL windows limit accepted ingress requests to 10/minute per session and 30/minute
per transport-peer IP, and creation/reset to five/hour per IP. Rates survive cookie deletion, reset,
and API replication. Raw IP addresses are not stored; window keys contain SHA-256 digests and are
removed after expiry. The API does not trust caller-supplied forwarding headers: behind a reverse
proxy its peer IP is conservatively shared unless trusted forwarding is configured by the host.
Limits return 429; unknown, expired, reset, or disabled demo Source URLs return generic 404.

Only persisted simulator configuration selects the internal HTTP receiver transport. URLs and
incoming headers cannot activate it. Requests use the normal signed envelope, timeout, response
capture, Attempt completion, and retry policy; no socket or DNS exception is added to private SSRF
protection. Simulator modes are 200, permanent 400, retryable 500, timeout, and 429 with a fixed,
bounded `Retry-After: 30`. Changing the mode affects future Attempts, including automatic retries.
There is deliberately no configurable simulator URL or caller-supplied retry delay.

`POST /api/demo/reset` atomically deletes the previous Organization and history and provisions a
new session. Its old cookie and ingress key no longer authorize access. Expiry denies access at
24 hours even before physical cleanup. Every minute, a cleanup service claims at most 32 expired
sessions with `FOR UPDATE SKIP LOCKED`, locks their Destinations in the queue's lock order, deletes
Events/Deliveries/Attempts, then removes their Organizations. It also removes at most 256 expired
rate windows. Cleanup continues while the demo switch is off; private Organizations are not selected.
No lock spans outbound I/O. An in-flight simulated response may finish after reset, but its deleted
history cannot be resurrected; no real external side effect is involved.

Apply the additive `AddDemoSessions` migration explicitly before starting this version. No production
migration, deployment, or automatic processor activation is performed by this change. The playground
uses generated management contracts, Angular Query, and the existing SignalR cancel-before-invalidate
flow for HTTP resynchronization, including session counts after external curl ingestion. Losing hints
does not lose data; reconnect and Refresh history refetch authoritative retained history.

## Retention and privacy-safe observability (issue #16)

`RetentionCleanupWorker` runs only in the worker role and probes once per minute when idle, even when `Demo:Enabled` and
`Delivery:Enabled` are false, without resolving encryption keys. Each pass preserves the existing
32-session/256-rate-window demo cleanup and deletes at most 32 private Events received at or before
UTC now minus 30 days. While private deletion progresses or a demo batch is full, the next pass runs
after a 100 ms yield, without retaining locks. An expired backlog does not wait a minute between batches.
The Event's reception instant anchors its entire history: Deliveries, Attempts, excerpts, and even
recent Replays expire together, including Pending, Processing, or Paused work. Private Organizations
and configuration survive; deleting an Event releases its Source-scoped Idempotency Key.
Demo Organizations and their data instead use the session's absolute 24-hour expiry.

Private cleanup selects identifiers and reception instants only, locks the associated Destinations in ID order, then claims
Events with `FOR UPDATE SKIP LOCKED`. An Event is skipped if any of its Destinations could not be
locked. This preserves Destination-before-Delivery ordering with claims, completion, configuration,
and Replay; concurrent cleaners never delete the same history twice. If a whole page is locked,
keyset pagination continues beyond that page in a fresh transaction, including tied reception times,
so an unavailable receiver cannot hide independent Events. No lock spans outbound I/O.
A waiting Replay rechecks that its original still exists after taking the Destination lock and returns
not found if retention won. Late completion cannot resurrect deleted history. A request already sent
to a private receiver may still have an external effect after retention; fencing protects stored data,
not the remote side effect. Data-free Event invalidations commit with deletion so history and
statistics can refetch. Physical deletion is periodic, not an exact-time database TTL; a locked batch
is retried on a subsequent probe. Monitor cleanup and queue health rather than treating
30 days as a guarantee that every byte disappears at that exact instant.

Telemetry is an explicit allowlist, not a blacklist of known secret field names. All built-in log
providers accept only reviewed Delivery worker, retention worker, and history-listener categories at
Information or above. Framework HTTP, EF Core, Npgsql, HttpClient, authentication, and exception logs
are omitted even if deployment logging is set to Trace. Console and OTLP scopes are disabled.
Reviewed logs use constant messages and numeric operational fields; never pass an exception object,
payload, URL, arbitrary header, or excerpt to these categories. Review the allowlist when adding a
new logging category. Host startup and raw SQL diagnostics are intentionally unavailable in app logs;
readiness probes, safe HTTP status/timing telemetry, and generic worker failures remain available.

Optional OTLP export subscribes only to the application-owned `Delivr` ActivitySource and Meter,
not automatic ASP.NET, Npgsql, or HttpClient instrumentation. HTTP spans contain a route template
(or `unmatched`), a bounded method, status, and duration, never the actual ingress path, query, host,
or headers. Delivery spans contain Event/Delivery/Destination identifiers, Attempt number, status,
and fixed error codes. Correlation IDs survive, but caller tracestate and baggage do not. No exception
event or response diagnostic is recorded. Payloads and excerpts remain available only through
authorized retained history, not telemetry.

| Metric | Meaning / bounded labels |
| --- | --- |
| `delivr.http.duration` | Seconds per request; route template, method, response status |
| `delivr.attempt.duration` | Milliseconds of completed Attempts; durable Delivery status |
| `delivr.delivery.outcomes` | Committed Attempt outcomes; durable Delivery status |
| `delivr.lease.recoveries` | Count of recovered expired leases |
| `delivr.retention.deleted` | Deleted roots; `private_event` or `demo_session` |
| `delivr.queue.depth` | Minute snapshot; Pending, Retrying, Processing, or Paused |

Metrics never label by technical ID or content. Queue snapshots are database-wide values reported
by each replica: select one replica or take a maximum, do not sum them. Attempt/deletion/recovery
counters are per-process contributions and may be summed across replicas. These are operational
diagnostics, not a transactional billing ledger. No migration, deployment, or default feature
activation is introduced by this change.

## Runtime composition (issue #17)

One backend artifact/image selects `Runtime:Role=Api|Worker` (environment variable
`Runtime__Role`), defaulting to `Api`. Unknown roles fail startup. API composition owns
authentication, ingress, management, SignalR and its PostgreSQL history listener;
it never starts Delivery or retention workers. Worker composition registers only
the processing handler, infrastructure, retention and the opt-in Delivery processor,
with `/health/live` and `/health/ready` as its only HTTP routes. It has no management,
ingress, authentication or SignalR surface. Keep its probe port internal.

Both roles use database-independent liveness and database-connectivity readiness.
Readiness does not attest schema compatibility or active processing. The `migrate`
command applies EF migrations explicitly and exits, and `create-user` retains
transactional Owner provisioning. Neither command starts HTTP or hosted workers;
neither runtime migrates on startup. OpenAPI generation always composes the API
without infrastructure, regardless of runtime configuration.

On SIGTERM the host drains HTTP requests, stops the API listener, and cancels worker
claims and outbound I/O within the default 30-second shutdown budget. Unfinished
Attempts retain their leases and recover through the existing expiry/Abandoned path;
shutdown cannot establish whether the remote receiver already acted. Compose grants
40 seconds, uses one image for both roles and explicit one-shot tooling, and removes
unused Redis. No Kubernetes packaging, production migration, deployment or default
Delivery/Demo activation is introduced. See the [backend runbook](../apps/backend/README.md)
for local commands and rollout order.

## Cross-cutting conventions

- Expected business or validation failures are typed results; exceptions represent unexpected failures.
- HTTP validation responses use `Results.ValidationProblem`; other HTTP failures use `Results.Problem` when a problem-details body is appropriate.
- Do not expose passwords, hashes, connection strings, SQL parameters, or other secrets in logs or telemetry.
- OpenTelemetry export is optional and configured through `OpenTelemetry:OtlpEndpoint`.
- Record consequential architectural changes as ADRs; do not create ADRs for routine implementation details.
