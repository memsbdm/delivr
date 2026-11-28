# Delivr.Application guidance

This project owns use cases and the ports they require.

- Use the `application-feature-pattern` skill for commands, results, handlers, and abstractions.
- Keep feature slices under `Features/<Feature>/`.
- Put repository contracts in `Abstractions/Persistence/` and other technical ports in a focused `Abstractions/<Concern>/` folder.
- Depend only on Domain types and abstractions owned here; do not reference ASP.NET Core, EF Core, or Infrastructure.
- Model expected failures explicitly and keep handlers free of HTTP status codes.
- Pass cancellation tokens through all asynchronous calls.

Verify with `dotnet build Delivr.Application/Delivr.Application.csproj --no-restore` and the relevant unit tests.
