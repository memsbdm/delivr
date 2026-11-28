# Use PostgreSQL as the durable delivery queue

## Status

Accepted

## Context

DelivR already persists events and deliveries in PostgreSQL. Introducing a broker would create a second durability boundary and additional operations for the initial scale, while naïve database polling could duplicate claims, block workers, or hold transactions open during network calls.

## Decision

PostgreSQL is the initial durable delivery queue. Workers claim bounded batches of due deliveries using `FOR UPDATE SKIP LOCKED`, assign expiring leases with unique tokens, and commit before making HTTP calls. Completion requires the current lease token, so an obsolete worker cannot overwrite a recovered delivery. Expired work is reclaimable. Global and per-destination concurrency are bounded through environment configuration. The initial API process hosts the `BackgroundService`, which can be disabled so the same worker composition can later run separately.

The global retry policy permits eight attempts with jittered delays around 5 seconds, 30 seconds, 2 minutes, 10 minutes, 1 hour, 4 hours, and 12 hours after the initial attempt. A bounded valid `Retry-After` may replace the calculated delay.

## Alternatives

- Introduce RabbitMQ or another external broker immediately.
- Hold a database transaction open throughout the destination call.
- Use in-memory background work.
- Run a separate worker deployment from the first release.

## Consequences

Queue behavior depends on PostgreSQL and requires real integration tests for concurrent claims, lease expiry, token fencing, and crash recovery. The design avoids extra infrastructure now while preserving a clear extraction path if throughput or deployment needs change.
