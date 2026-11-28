# Make delivery execution bounded and auditable

## Status

Accepted

## Context

Webhook calls can hang, return large or sensitive diagnostic bodies, or be interrupted after the destination received the request but before DelivR recorded the result. Without explicit bounds and history, these cases exhaust workers or disappear from operational evidence.

## Decision

Deliveries use explicit Pending, Processing, Retrying, Delivered, and Failed states with transitions owned by a testable domain module. A worker creates an attempt before the HTTP call. Lease recovery marks an unfinished attempt Abandoned, counts it toward the eight-attempt limit, and schedules the delivery according to the retry policy. Each call has a 10-second deployment-configurable timeout. An attempt retains the status code, duration, selected safe response headers, normalized error, and at most 4 KiB of response body as sensitive application data, never telemetry.

Inbound bodies are limited to 1 MiB, and retained headers have bounded count and cumulative size. Oversized requests are rejected before persistence. These deployment limits are not configurable per source or destination in the initial product.

## Alternatives

- Create attempts only after a response is received.
- Allow unbounded HTTP timeouts and response capture.
- Treat a recovered attempt as if it never happened.
- Infer retry state solely from the next-attempt timestamp.

## Consequences

Crash ambiguity remains honest and visible, and destinations must tolerate a duplicate after an abandoned attempt. Response excerpts require the same authorization and retention controls as webhook payloads.
