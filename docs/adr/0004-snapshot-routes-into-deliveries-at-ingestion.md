# Snapshot routes into deliveries at ingestion

## Status

Accepted

## Context

An event may be routed according to the configuration that existed when it arrived or according to whatever routes exist when a worker later processes it. Dynamic routing would make an accepted event's destinations change after ingestion and could produce surprising omissions or additions.

## Decision

When DelivR accepts an event, it creates one durable delivery for every active destination routed from the source, in the same database transaction as the event. Routes may only connect sources and destinations in the same project. Later route changes do not alter existing deliveries.

## Alternatives

- Resolve destinations when a worker processes the event.
- Store the event transactionally but create deliveries asynchronously through a separate outbox flow.

## Consequences

The accepted event and its fan-out are atomic and historically stable. Adding an external broker later may justify revisiting the transaction boundary and introducing an outbox.
