# Sign outbound deliveries with Standard Webhooks

## Status

Accepted

## Context

DelivR becomes a new sender when it forwards an event to a destination. The destination therefore needs a consistent way to authenticate DelivR, detect modification, resist replay, and deduplicate retries. Inbound providers use incompatible signature schemes, so a generic inbound HMAC protocol would not verify providers such as Stripe or GitHub.

## Decision

Every outbound delivery follows the Standard Webhooks HMAC-SHA256 scheme over `identifier.timestamp.raw-body`, using the stable delivery identifier, a fresh Unix timestamp for each attempt, and the exact raw body. Each destination has an independent signing secret. Planned rotation sends signatures from both active secrets; suspected compromise revokes the old secret immediately.

The initial product performs no generic inbound HMAC verification. Provider-specific verification, beginning potentially with Stripe, is deferred to dedicated adapters that follow the provider's maintained library and exact protocol. Until such an adapter exists, inbound authentication is not claimed.

After the event and its deliveries commit, ingestion returns `202 Accepted` with the event identifier and a duplicate indicator. Reusing an idempotency key for the same source returns the existing event and creates no deliveries.

## Alternatives

- Invent a DelivR-specific signature format.
- Add a generic inbound HMAC mode that is incompatible with major providers.
- Forward a provider's original signature as proof that the outbound request came from DelivR.
- Send outbound deliveries without authentication.

## Consequences

Raw bytes must remain available for outbound signing. Documentation must explain timestamp freshness, constant-time signature comparison, and delivery-ID deduplication to destination implementers. Provider adapters can be added independently without changing the delivery protocol.
