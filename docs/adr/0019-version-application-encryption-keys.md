# Version application encryption keys

## Status

Accepted

## Context

Signing secrets must be recoverable by DelivR, so they are encrypted rather than hashed. Replacing a single unversioned encryption key would make existing ciphertext unreadable or require a risky all-at-once migration.

## Decision

Encrypted values record a key version. DelivR receives one active encryption key for new writes and may receive older keys for reads. Rotation can therefore re-encrypt stored values progressively before an old key is removed. Key material remains outside the database and application image.

## Alternatives

- Use one permanent encryption key.
- Replace the key and re-encrypt every value atomically.
- Store signing secrets in plaintext.

## Consequences

Missing key versions fail explicitly rather than corrupting data. Key provisioning and backup remain deployment responsibilities, while version selection and progressive re-encryption belong to the application.
