# Preserve history when configuration is disabled

## Status

Accepted

## Context

Sources and destinations participate in immutable event and delivery history. Physically deleting them would make retained records difficult to understand, while treating destination deactivation as affecting only future events would still allow queued traffic to reach an endpoint the operator intended to stop.

## Decision

Projects, sources, and destinations with history are archived rather than physically deleted. An inactive or archived source rejects ingestion with the same generic 404 response as an unknown routing key. Disabling a destination prevents new deliveries and pauses its Pending or Retrying deliveries; an already Processing attempt may finish. Reactivation makes paused deliveries eligible again without erasing their history. Events already accepted for a disabled source continue normally.

## Alternatives

- Cascade-delete historical data with configuration.
- Let already queued work continue after a destination is disabled.
- Reveal that a disabled source exists through a distinct response.

## Consequences

Delivery state includes Paused in addition to Pending, Processing, Retrying, Delivered, and Failed. Queries distinguish active and archived configuration, and authorization continues to apply to retained history.
