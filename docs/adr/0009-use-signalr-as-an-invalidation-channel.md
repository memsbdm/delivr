# Use SignalR as an invalidation channel

## Status

Accepted

## Context

The dashboard should reflect delivery changes without manual refresh. Server-Sent Events would satisfy the current one-way notification flow with less machinery, while SignalR adds groups, reconnection behavior, transport negotiation, and experience with the .NET real-time ecosystem.

## Decision

DelivR uses SignalR to notify authorized clients after database commits. Notifications identify stale data but do not carry authoritative application state; the Angular client invalidates and reloads the affected API queries. Reconnection always includes authorization, group re-subscription, and API resynchronization.

## Alternatives

- Server-Sent Events.
- Periodic polling only.
- Treat SignalR messages as the authoritative frontend state.

## Consequences

The database and HTTP API remain the source of truth, so lost or duplicated notifications do not corrupt the UI. SignalR authorization and cross-organization group isolation require integration tests.
