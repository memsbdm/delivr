---
name: test-pattern
description: Add or change DelivR domain, Application, PostgreSQL, or API pipeline tests.
---

# DelivR test pattern

Test observable behavior at the owning boundary.

- Domain and Application tests use small fakes for real ports. Reuse `FakeUserRepository` for repository behavior instead of creating a fake for every one-method interface.
- PostgreSQL behavior uses the shared Testcontainers fixture and real migrations. Never claim repository or transaction coverage with an in-memory EF provider.
- API tests run the real ASP.NET pipeline. Migrate the test database before starting `WebApplicationFactory`; starting the host first can cache Data Protection keys that a later database reset deletes.
- Deserialize named endpoint response records directly. Use raw JSON only when the test intentionally verifies absence, casing, or wire-level shape.
- Controlled time belongs in Domain or Application tests when behavior depends on it. Do not add a clock dependency to the HTTP layer solely to make cookie expiry testable; assert the emitted cookie against its configured lifetime.
- The project deliberately has no automated frontend test suite. Frontend verification is formatting, type checking, production build, and requested manual accessibility checks.

Completion: each behavior is tested through the real seam that owns it, without introducing production dependencies solely for testing.
