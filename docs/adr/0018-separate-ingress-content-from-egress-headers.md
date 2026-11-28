# Separate ingress content from egress headers

## Status

Accepted

## Context

Incoming webhook headers may contain provider credentials, cookies, hop-by-hop fields, or signatures that are invalid and unsafe for a different receiver. Blind forwarding would leak security context across trust boundaries.

## Decision

DelivR preserves the raw body and its content type for delivery but constructs outbound headers itself. These include DelivR identifiers, timestamp, versioned signature, and user agent. Other inbound headers are retained only according to the bounded storage policy and are not forwarded automatically. An event with no active route is still accepted and retained with zero deliveries.

## Alternatives

- Forward every inbound header unchanged.
- Reject events when no route is active.
- Transform all event bodies into a DelivR-specific JSON envelope.

## Consequences

Destinations receive faithful content without inheriting the source's authentication context. Explicit metadata forwarding can be designed later if a real integration requires it. Initial dashboard statistics query indexed retained data directly; aggregate tables are deferred until measurements justify them.
