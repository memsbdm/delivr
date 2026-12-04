# Use SignalR as an invalidation channel

## Status

Accepted

## Context

The dashboard should reflect delivery changes without manual refresh. Server-Sent Events would satisfy the current one-way notification flow with less machinery, while SignalR adds groups, reconnection behavior, transport negotiation, and experience with the .NET real-time ecosystem.

## Decision

DelivR uses SignalR to notify authorized clients after database commits. Notifications identify stale data but do not carry authoritative application state; the Angular client invalidates and reloads the affected API queries. Reconnection always includes authorization, group re-subscription, and API resynchronization.

PostgreSQL `LISTEN/NOTIFY` carries the hints between processes. Repositories enqueue a bounded
Organization/Event identifier in the same transaction as ingestion, Replay, claim, completion,
lease recovery, or Destination pause/resume. PostgreSQL releases the notification only when that
transaction commits and discards it on rollback. Each API instance listens on its own dedicated
database session and forwards to its local authorized SignalR group. No Redis backplane or durable
outbox is needed for this explicitly lossy channel.

After a database listener reconnects, it asks connected clients to resynchronize through HTTP;
browser reconnects reauthorize their subscription before invalidating history and detail queries.
Failed initial browser connections also retry. The HTTP API remains usable when the listener is
unavailable. A dedicated session requires direct PostgreSQL access or session pooling, not a
transaction-pooling proxy. Demo Sessions will use their own isolated Organizations when #15 adds
their persisted authentication boundary; anonymous connections are denied until then.

## Alternatives

- Server-Sent Events.
- Periodic polling only.
- Treat SignalR messages as the authoritative frontend state.
- Redis backplane or durable outbox for non-authoritative hints.

## Consequences

The database and HTTP API remain the source of truth, so lost or duplicated notifications do not corrupt the UI. SignalR authorization and cross-organization group isolation require integration tests.
