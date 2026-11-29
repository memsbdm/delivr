---
name: persistence-pattern
description: Change DelivR EF Core mappings, repositories, PostgreSQL transactions, migrations, or ASP.NET Data Protection persistence.
---

# DelivR persistence pattern

Keep EF Core in Infrastructure. Map each entity with `IEntityTypeConfiguration<T>` and keep `AppDbContext.OnModelCreating` limited to applying configurations.

## Transactions and repositories

- Make multi-aggregate invariants atomic in one repository operation. User provisioning creates `Organization` and `User` in one PostgreSQL transaction and converts the email unique-constraint race into the typed duplicate outcome.
- Keep database constraints authoritative. Do not replace the unique constraint with a check-then-insert sequence.
- Use the existing repository when it owns the same data and transaction; avoid a parallel one-method persistence abstraction.

## Shared cryptographic state

Persist ASP.NET Data Protection keys through `AppDbContext` and `PersistKeysToDbContext<AppDbContext>()`. DelivR already requires PostgreSQL, so the database is the shared key ring for restarts and API replicas. Do not add a filesystem volume or a custom fixed environment-key cookie protector.

## Migrations

Generate migrations with the EF CLI. Review the migration, designer, and snapshot together. Preserve existing rows with an explicit backfill before making new columns required.

Completion: mappings, migration, snapshot, transaction behavior, and PostgreSQL integration coverage agree.
