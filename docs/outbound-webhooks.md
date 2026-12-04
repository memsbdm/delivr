# Outbound webhook security

DelivR delivers the exact Event bytes and Content-Type by HTTPS POST. It does not
parse or wrap the body, or forward source credentials, cookies, or provider signatures.
The protocol authenticates **DelivR**, not the original producer.

## Standard Webhooks v1

Each request has `webhook-id` (the stable Delivery UUID), `webhook-timestamp`
(Unix seconds at signing), and `webhook-signature` (space-separated `v1,BASE64`
values). `DelivR-Delivery-Id`, `DelivR-Event-Id`, `DelivR-Timestamp`, and the
`DelivR/0.1` User-Agent remain available as metadata. Trust the standard signed
headers for authentication; the Event ID and Content-Type are not signed.

The signing input is UTF-8 `delivery-id.timestamp.` followed by the **raw body
bytes**. The HMAC-SHA256 key is the Base64-decoded part of the Destination's
`whsec_` secret, not the textual secret. The digest is Base64 encoded.
Retries preserve `webhook-id` and generate the timestamp and signatures anew.
Attempts within the same Unix second can have identical timestamps/signatures.

Use a maintained [Standard Webhooks library](https://github.com/standard-webhooks/standard-webhooks)
or the runnable [Python verification example](examples/verify_webhook.py).
The example uses only the standard library, checks a ±5-minute freshness window,
compares signatures in constant time, and handles multiple signatures/keys.
Pass the unmodified request bytes, request headers, and secrets from your trusted
configuration. Reject duplicate standard headers in your HTTP server. Never choose
a verification secret from request data, and never log secrets or signature values.

After verification, use the returned Delivery ID as a **transactional idempotency
key** for your side effects. A fresh signature does not mean a new Delivery.
Retain deduplication records for your full replay/retry horizon, not just five
minutes (the planned private-history retention policy is 30 days). Deliveries are at-least-once
and unordered. A Replay has a new Delivery ID and is not the same deduplication key.

Run the example's public test vectors, including altered bytes, altered identity,
altered timestamp, rotation, and both freshness boundaries:

```bash
python3 -m unittest discover -s docs/examples -v
```

## Signing-secret rotation

Authenticated management endpoint:
`POST /api/projects/{projectId}/destinations/{destinationId}/rotate-signing-secret`.

- `{"overlapHours": 24}`: generate a new random 32-byte secret, retain the current
  secret for 24 hours, and sign with both. Allowed overlap: **1–168 hours**.
- `{"overlapHours": null}` (or `{}`): replace the current secret and discard all
  previous secrets immediately. Use this after suspected compromise; update the
  receiver's trusted secrets out of band and remove compromised keys there too.

The `200` response contains `signingSecret` and `previousSecretExpiresAt`, with
`Cache-Control: no-store`. The secret is shown only on creation/rotation, never
on ordinary Destination reads. Archived Destinations return `409`; inaccessible
Destinations return `404`. Rotations serialize on the Destination row, including
concurrent requests. At most the current and immediately preceding secret survive;
another rotation replaces the previous overlap. At the exact expiry instant, only
the current secret is used.

Workers read the currently active encrypted secrets again after claim and before
signing, bypassing tracked Destination snapshots. A request already signed/in flight
cannot be recalled; revocation affects subsequent secret selections, not packets
already emitted. In-flight calls remain bounded by the configured HTTP timeout.
Secrets are encrypted with versioned AES-256-GCM keys; each overlapping ciphertext
keeps its own encryption-key version. Keep older encryption keys available until
all ciphertext using them has been re-encrypted or removed. Missing keys fail
closed: no unsigned fallback request is sent.

## Connection-time SSRF policy

The same address policy applies at URL validation and after DNS resolution, before
opening the socket. All returned addresses must be public, including IPv4-mapped
IPv6; empty and mixed public/private answers are rejected. The socket connects
directly to a validated IP, with no second hostname lookup, while TLS still checks
the original hostname/certificate. Proxies are disabled so environment proxy
settings cannot bypass this check. Connections are not pooled across Attempts:
each Attempt resolves and validates again, including after DNS rebinding.

Denied ranges include loopback, RFC1918, CGNAT, link-local, metadata endpoints
(including Azure's `168.63.129.16`), multicast, documentation, benchmarking,
IPv4 reserved ranges, IPv6 non-global-unicast, special-purpose `2001::/23`,
documentation `2001:db8::/32` and `3fff::/20`, and transition `2002::/16`.
This intentionally conservative policy also refuses special-purpose subranges
that have globally reachable exceptions. There is no private-network allowlist
or deployment bypass switch. Use a public HTTPS receiver instead.

**No redirects are followed**, even public-to-public redirects. A `3xx` is a
permanent Delivery failure, so redirect chains cannot reach private/metadata
services or leak signed payloads. Update the configured URL rather than relying
on redirects. Blocked destinations have no HTTP status and the normalized error
`destination_blocked`; they consume the bounded retry budget without network I/O.

Stored URLs remain readable if a later policy rejects them. Workers record a
blocked Attempt instead of failing to load the Destination and starving the queue;
creation and edits still require a URL that passes the current policy.

The processor remains opt-in (`Runtime__Role=Worker` and `Delivery__Enabled=true`);
the API role never runs it. Apply the
`AddDestinationSigningSecretRotation` migration explicitly before deploying this
version; existing current secrets are preserved. Configure the shared encryption
key ring before enabling workers. Network-level egress restrictions remain
recommended defense in depth: application IP checks cannot detect every custom
route or deployment-specific public-to-private translation.
