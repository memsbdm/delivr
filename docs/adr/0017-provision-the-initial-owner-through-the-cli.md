# Provision the initial owner through the CLI

## Status

Accepted

## Context

The private application needs an initial owner but deliberately has no public registration. A temporary bootstrap endpoint would add a remotely reachable security-sensitive path and lifecycle state solely for deployment initialization.

## Decision

The backend provides a CLI command that creates the initial user, personal organization, owner membership, and required credentials transactionally. It refuses unsafe duplicate initialization. No HTTP registration or bootstrap endpoint is exposed in the deployed application.

## Alternatives

- Expose a secret-protected first-run HTTP endpoint.
- Seed a fixed account or password into the image or migration.
- Enable public registration and remove it manually after setup.

## Consequences

Deployment documentation must show how to invoke the command safely. Credential input must not appear in shell arguments, image layers, logs, or migration history.
