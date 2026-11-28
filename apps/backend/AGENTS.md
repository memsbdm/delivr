# Repository guidance

This repository is a .NET 10 starter built with ASP.NET Core Minimal APIs, Entity Framework Core, PostgreSQL, xUnit, and OpenTelemetry.

## Working agreements

- Keep this file small and repository-wide. Put project-specific rules in the nearest `AGENTS.md`.
- Read `docs/backend-architecture.md` before changing project boundaries or dependency directions.
- Follow `.editorconfig`; warnings and style diagnostics are treated as build failures.
- Do not edit `bin/` or `obj/`.
- Generate EF Core migrations with the CLI. Review generated migrations and snapshots together; never update only one of them.
- Keep secrets out of tracked configuration. Use user secrets locally and the platform secret store in production.

## Verification

- Lefthook formats and stages code before commits and runs the full test suite before pushes.
- Run `dotnet build --no-restore` after code changes when packages are already restored.
- Run `dotnet test` before committing behavior changes. Integration tests require Docker.
- Run `dotnet format --verify-no-changes` when a change affects formatting or analyzers.

## Git

- Use Conventional Commits: `type(scope): short description`.
- Write commit subjects and bodies in English.
- Prefer a feature or concern as scope, for example `feat(auth): ...`, `fix(persistence): ...`, or `chore(observability): ...`.

## Agent skills

### Repository patterns

Repository-specific skills live in `.agents/skills/`:

- `endpoint-pattern` for Minimal API endpoints and HTTP response mapping.
- `application-feature-pattern` for commands, results, handlers, and application abstractions.
- `domain-model-pattern` for entities, value objects, and domain validation.
- `persistence-pattern` for EF Core, repositories, configurations, and migrations.
- `test-pattern` for unit and PostgreSQL integration tests.

### Issue tracker

Issues and PRDs are tracked in GitHub Issues for `memsbdm/delivr`. See `docs/agents/issue-tracker.md`.

### Triage labels

Use the default triage labels. See `docs/agents/triage-labels.md`.

### Domain docs

This is a single-context repository with its glossary in `CONTEXT.md` and ADRs in `docs/adr/`. See `docs/agents/domain.md`.

## Documentation

- Architecture and dependency rules: `docs/backend-architecture.md`.
- Consequential decisions: `docs/adr/`.
