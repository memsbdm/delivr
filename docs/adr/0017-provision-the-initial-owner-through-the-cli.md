# Provision private users through the CLI

## Status

Accepted

## Context

The private application needs owner users but deliberately has no public registration. A bootstrap endpoint would add a remotely reachable security-sensitive path and lifecycle state solely for account provisioning.

## Decision

The backend exposes a `create-user` CLI mode from the API artifact. It prompts for full name, email, and password, then creates the User and their invisible Organization transactionally. Each User owns exactly one Organization directly; there is no association table or role model. The command may create multiple isolated Users and rejects normalized duplicate emails. No HTTP registration or bootstrap endpoint is exposed in the deployed application.

## Alternatives

- Expose a secret-protected first-run HTTP endpoint.
- Seed a fixed account or password into the image or migration.
- Enable public registration and remove it manually after setup.

## Consequences

Deployment documentation must show how to invoke the command safely. Credential input must not appear in shell arguments, image layers, logs, or migration history. Organization identity remains an internal partition key and is not exposed by the authenticated identity endpoint.
