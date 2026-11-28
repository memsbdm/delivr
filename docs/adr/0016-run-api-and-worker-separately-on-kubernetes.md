# Run the API and worker separately on Kubernetes

## Status

Accepted

## Context

The initial queue design allowed a worker to be hosted inside the API process for a simple single-host deployment. DelivR will instead be deployed by its owner to an existing Kubernetes environment, where API traffic and background processing have distinct scaling and lifecycle concerns.

## Decision

The same backend image supports separate API and worker workloads. The API workload disables background delivery processing; the worker workload is not publicly exposed. Kubernetes-specific packaging, cluster provisioning, PostgreSQL operations, ingress, backups, and a Helm chart are owned outside the DelivR product scope. Local development remains Docker Compose based, and the unused Redis service is removed.

## Alternatives

- Run the worker inside every API pod.
- Build unrelated API and worker images.
- Add and maintain a DelivR Helm chart.

## Consequences

Application configuration must select the runtime role, and graceful shutdown and health signals must suit each workload. Queue correctness cannot rely on a fixed worker replica count. This decision supersedes the initial co-hosting choice recorded in ADR-0011 while retaining its PostgreSQL queue design.
