# Separate the public demo from private destinations

## Status

Accepted

## Context

DelivR must be immediately demonstrable by an anonymous visitor and also useful for the owner's personal projects. Allowing anonymous visitors to configure arbitrary outbound URLs would expose DelivR as a proxy and create SSRF and abuse risks.

## Decision

Anonymous visitors operate in isolated, temporary, quota-bound demo sessions and can deliver only to DelivR's built-in destination simulator. Authenticated private projects may configure real HTTPS destinations. Demo data expires automatically and can be reset by the visitor.

## Alternatives

- Require a real account for every demonstration.
- Permit anonymous delivery to arbitrary Internet destinations.
- Make the entire product a non-functional simulation.

## Consequences

The demo and private application share the real delivery engine but have distinct provisioning and outbound-destination policies. Private outbound delivery still requires SSRF protections appropriate to a publicly deployed service.
