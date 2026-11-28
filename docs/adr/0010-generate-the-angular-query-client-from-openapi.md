# Generate the Angular Query client from OpenAPI

## Status

Accepted

## Context

The Angular application needs typed HTTP operations, server-state caching, mutations, and SignalR-triggered invalidation. Maintaining DTOs and request functions manually would duplicate the ASP.NET Core contract and allow the two sides to drift.

## Decision

ASP.NET Core emits a deterministic OpenAPI contract with stable operation names, explicit success responses, and `ProblemDetails` or `ValidationProblemDetails` errors. Orval generates the Angular client directly with its Angular Query client and Angular `HttpClient` transport. Dates remain ISO-8601 UTC strings and wire enums are stable strings. The OpenAPI artifact and generated client are committed; CI regenerates both and fails on uncommitted drift. Generated files are never manually edited, and handwritten facades exist only for meaningful feature composition.

## Alternatives

- Maintain Angular DTOs and request services manually.
- Generate a plain HTTP client and wrap every operation by hand for TanStack Query.
- Use fetch instead of Angular `HttpClient`.

## Consequences

Endpoints require stable names and complete OpenAPI metadata. Contract changes are visible in review, and the frontend can build without a running backend. The management API remains unprefixed by a version for the initial product; compatibility is maintained through the reviewed contract until real external clients justify explicit API versioning.
