# Provide an isolated bounded demo session

## Status

Accepted

## Context

The public demonstration must be immediately usable without creating an account, but anonymous resource creation and outbound delivery would invite abuse and distract from the delivery scenario.

## Decision

An anonymous visitor receives a secure random session cookie, without email or browser fingerprinting. The session owns an invisible Organization so its Projects use the same tenancy boundary as private data without a User or role. The 24-hour session contains one preconfigured project, source, and controlled HTTP destination simulator and is limited to 100 events plus conservative ingestion-rate and IP-rate limits. The simulator can return 200, 400, 500, timeout, and a bounded `Retry-After`; the delivery engine performs the real persisted delivery flow. The playground can send a fictional event itself and exposes an equivalent copyable curl command. A global kill switch can disable demo provisioning and ingestion. CAPTCHA is deferred unless observed abuse warrants it.

## Alternatives

- Require account registration for the demo.
- Allow anonymous creation of arbitrary resources and destinations.
- Put a CAPTCHA in the initial flow.
- Demonstrate delivery with a frontend-only simulation.

## Consequences

Demo provisioning, quota enforcement, expiry cleanup, IP limiting, reset, and the kill switch are product behaviors that require integration tests. The simulator exercises the same persistent delivery engine as private projects.
