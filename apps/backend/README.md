# .NET Delivr

Minimal .NET 10 API using ASP.NET Core Minimal APIs, Entity Framework Core and PostgreSQL 18.

## Getting started

Store the development connection string outside the repository:

```bash
dotnet user-secrets set \
  "ConnectionStrings:Delivr" \
  "Host=localhost;Port=5432;Database=delivr;Username=delivr;Password=delivr-dev-password" \
  --project Delivr.Api

dotnet user-secrets set \
  "SecretEncryption:ActiveKeyVersion" \
  "v1" \
  --project Delivr.Api
dotnet user-secrets set \
  "SecretEncryption:Keys:v1" \
  "$(openssl rand -base64 32)" \
  --project Delivr.Api
```

Start PostgreSQL, restore packages and run the API:

```bash
docker compose up -d
dotnet restore
dotnet ef database update \
  --project Delivr.Infrastructure \
  --startup-project Delivr.Api
dotnet run --project Delivr.Api -- create-user
dotnet run --project Delivr.Api
```

`create-user` prompts for a full name, email, and password. It creates the User and their isolated Organization in one transaction. Never pass credentials as command-line arguments.

In a published container, use the same image with the CLI argument:

```bash
docker run --rm -it <delivr-image> create-user
```

ASP.NET Core stores its Data Protection key ring in PostgreSQL so seven-day sessions survive container replacement and remain valid across API replicas.

Destination signing secrets use the separately configured versioned AES-256 key ring. To rotate it, retain old entries under `SecretEncryption:Keys`, add a new 32-byte Base64 key, and change `SecretEncryption:ActiveKeyVersion`. Removing an old key makes records encrypted with that version unreadable.

The credentials in `compose.yml` are intended for local development only. Use a secret manager in production.

Health probes are available at:

- `/health/live` — the API process is running.
- `/health/ready` — the API can connect to PostgreSQL.

## Tests

`Delivr.UnitTests` has no external dependencies. `Delivr.IntegrationTests` starts a disposable PostgreSQL 18 container and requires Docker.

```bash
dotnet test
```

## Git hooks

Install [Lefthook](https://lefthook.dev/install/) on your machine, then install the repository hooks once after cloning:

```bash
lefthook install
```

The pre-commit hook formats code and stages its fixes. The pre-push hook runs all tests and therefore requires Docker for the integration-test PostgreSQL container.
