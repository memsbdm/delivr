# Preserve events and delivery history

## Status

Accepted

## Context

Parsing every inbound message as JSON or reconstructing it for delivery can alter bytes and excludes valid webhook content types. Resetting an existing delivery during a manual replay would also erase the distinction between automatic processing and an operator action.

## Decision

DelivR stores the immutable raw event body, its content type, and a controlled set of headers. Valid JSON may receive a formatted presentation, but storage and delivery do not depend on JSON. Every transmission creates an immutable attempt. A manual replay creates a new delivery linked to the original instead of resetting prior state.

## Alternatives

- Normalize and store only parsed JSON.
- Reuse and reset the original delivery on replay.
- Store only the latest attempt for each delivery.

## Consequences

Payload limits and retention are mandatory because raw bodies and complete history consume storage. The UI can present a readable view without changing the bytes used for delivery.
