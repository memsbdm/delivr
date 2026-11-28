# Block private networks for outbound delivery

## Status

Accepted

## Context

Authenticated private projects may configure arbitrary HTTPS destinations. Even though the initial private application has one trusted owner, stored destinations can be mistaken or compromised, and the service runs in an environment with network access that must not become reachable through webhook delivery.

## Decision

DelivR rejects localhost, private, link-local, metadata, and other reserved destination addresses. It validates after DNS resolution for every delivery attempt and revalidates every redirect target rather than relying only on URL validation at configuration time.

## Alternatives

- Trust all destinations configured by the owner.
- Validate only when a destination is saved.
- Maintain an explicit destination allowlist.

## Consequences

DelivR cannot deliver directly to private LAN services in its initial deployment. Personal destinations must expose a safe public HTTPS endpoint or use a future explicitly designed connector mechanism.
