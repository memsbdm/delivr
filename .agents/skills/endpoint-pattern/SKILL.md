---
name: endpoint-pattern
description: Create or change DelivR Minimal API endpoints, authentication responses, HTTP contracts, or CLI entry modes.
---

# DelivR endpoint pattern

Keep transport code shallow: parse transport input, call one Application handler, then map its typed result with `Results.*`.

## Contracts

- Define a small `Request` or `Response` record inside the endpoint class when only that endpoint uses it. Create a separate contract file only when multiple consumers genuinely share it.
- Map a simple domain entity to its response record inline. Introduce a presenter only when mapping has reusable conditional or aggregation logic.
- Return status-only authentication failures with `Results.Unauthorized()` or `Results.Forbid()`. Cookie redirect events set `401` or `403` directly. Add Problem Details only when the API contract requires a meaningful error payload.
- Prefer named response records over anonymous objects so OpenAPI and integration tests share the contract.

## Boundaries

- HTTP policy belongs in HTTP configuration. Configure cookie lifetime through `CookieAuthenticationOptions`; do not inject `TimeProvider` into an endpoint merely to calculate cookie expiry.
- Business validation, password hashing, persistence decisions, and rehash behavior belong in Application handlers.
- A CLI is another transport. Put console I/O under `Delivr.Api/Cli/`, call the Application handler directly, and never call the HTTP endpoint. `Program.cs` should only detect the mode and dispatch it.
- Keep one-off CLI input minimal and let the handler report typed validation errors. Prompt only for required values unless the user requests richer terminal behavior.

Completion: the endpoint contains no business rule, one-use contracts are co-located, and HTTP-only concerns have not leaked into Application.
