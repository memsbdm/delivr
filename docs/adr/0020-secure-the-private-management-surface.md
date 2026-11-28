# Secure the private management surface

## Status

Accepted

## Context

DelivR combines a publicly reachable ingestion and demo surface with a private owner console authenticated by cookies. The private application has one owner and deliberately omits a full account-lifecycle system, so its smaller authentication surface needs explicit boundaries.

## Decision

The management UI and API are served same-origin without generic CORS. Cookie-authenticated mutations use ASP.NET antiforgery integration with Angular. The owner password accepts 8 through 72 characters without composition rules and uses Microsoft's password hasher with rehash-on-login. A login creates a persistent cookie with an absolute seven-day lifetime; signing in again starts a new period. Login and private ingestion use deployment-configurable rate limits.

Source routing keys can be rotated with a bounded overlap during which old and new keys work, and the old key can be revoked immediately. Public ingestion does not rely on the management cookie.

## Alternatives

- Allow cross-origin management clients with credentialed CORS.
- Use indefinitely sliding login sessions.
- Require complex password composition rules.
- Rotate source keys with immediate mandatory cutover.

## Consequences

The Angular deployment and API share an origin. Authentication, antiforgery, expiry, rehash, rate limiting, and key overlap require backend integration tests. Public account lifecycle features remain outside scope.
