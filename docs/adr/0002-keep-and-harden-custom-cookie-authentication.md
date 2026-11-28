# Keep and harden the custom cookie authentication

## Status

Accepted

## Context

The starter already has a small custom user model and cookie authentication using Microsoft's password hasher. Full ASP.NET Core Identity would provide account recovery, email confirmation, lockout, MFA, external providers, and session revocation, but DelivR does not require public accounts: the private application is for its owner and the public demonstration uses anonymous isolated sessions.

## Decision

DelivR will retain its custom user model and cookie authentication instead of adopting the full ASP.NET Core Identity membership stack. Before public deployment, it must add antiforgery protection, authentication rate limits, persistent Data Protection keys, an explicit cookie lifetime policy, password rehash-on-login, and HTTP-level authentication tests. Password recovery, email confirmation, MFA, external login, and public registration remain outside the initial scope.

## Alternatives

- Replace the custom model with full ASP.NET Core Identity now.
- Expose the existing starter authentication publicly without additional hardening.

## Consequences

The authentication surface stays small and understandable, but DelivR owns the security and testing of that surface. A future requirement for public registration or account recovery must trigger a reassessment of this decision.
