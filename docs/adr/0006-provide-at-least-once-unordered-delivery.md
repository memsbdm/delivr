# Provide at-least-once unordered delivery

## Status

Accepted

## Context

An HTTP destination may receive a request even when DelivR cannot persist the successful result, so exactly-once delivery cannot be guaranteed. Preserving strict event order during retries would also block newer deliveries or require partitioned coordination that is disproportionate to the initial product.

## Decision

DelivR provides at-least-once delivery without ordering guarantees. A destination must tolerate duplicate and out-of-order events. Network errors, timeouts, HTTP 408, 429, and 5xx responses are retried using bounded exponential backoff with jitter and a bounded `Retry-After`; other 4xx responses fail permanently. The initial retry policy is global rather than destination-specific.

## Alternatives

- Claim exactly-once HTTP delivery.
- Serialize all deliveries per destination to preserve order.
- Make retry classification configurable per destination in the initial version.

## Consequences

Delivery state, leases, and attempts must make duplicate execution safe and observable. Documentation and the demonstration must state the guarantee precisely rather than implying stronger semantics.
