# Optimize the initial product for a technical portfolio

## Status

Accepted

## Context

DelivR could be developed either as an immediately commercial SaaS or as a portfolio project demonstrating Angular, C#, ASP.NET Core, and reliable asynchronous delivery. Building for immediate commercial operation would add billing, support, broad integrations, and operational work that do not strengthen the core demonstration proportionally.

## Decision

The initial product is optimized for a self-contained technical demonstration rather than real customer operation. It must nevertheless remain usable by its owner for a small number of personal projects outside the demonstration. The delivery core remains production-grade: events and delivery work are durably persisted, concurrent workers are safe, interrupted work is recoverable, organization boundaries are enforced, and security-sensitive behavior is tested rather than simulated.

## Alternatives

- Launch a commercially operable multi-customer SaaS from the first release.
- Build a shallow demonstration that simulates reliability behavior.

## Consequences

Scope is judged primarily by its contribution to a convincing technical demonstration and secondarily by its usefulness for the owner's personal projects. Commercial concerns may be deferred, but reliability and security properties that DelivR claims to demonstrate may not be faked.
