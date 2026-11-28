# Bound data retention and protect sensitive content

## Status

Accepted

## Context

DelivR stores raw webhook bodies and complete delivery histories, which may contain sensitive data and grow indefinitely. Signing secrets must remain available for cryptographic operations, while logs and traces are often copied into systems with broader access than application data.

## Decision

Private events, deliveries, and attempts expire after 30 days; demo sessions and their data expire after 24 hours. The initial product has no archival tier. Signing secrets are shown once, encrypted using key material kept outside the database, omitted from telemetry, and changed through rotation rather than retrieval. Logs and traces exclude payloads, sensitive headers, URL query values, and secrets while retaining technical identifiers, status, timing, and queue-health information.

## Alternatives

- Retain all event data indefinitely.
- Store retrievable secrets in plaintext.
- Include payloads and complete destination URLs in diagnostic telemetry.

## Consequences

Cleanup is a required product behavior and must be tested. Operators diagnose through metadata and authorized application views rather than sensitive telemetry. Retention configuration and archival may be added only when a real need appears.
