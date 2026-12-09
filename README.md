# ThinkSchool – Learning Log

[![Authorization Tests](https://github.com/iamtushar28/thinkbridge-thinkschool/actions/workflows/day-3-authorization.yml/badge.svg)](https://github.com/iamtushar28/thinkbridge-thinkschool/actions/workflows/day-3-authorization.yml)

## Day 1 – Top 10 Interview Concepts

Projects: [OrderManagement](day-1/OrderManagement/) (legacy refactor) · [QuotesApi](day-1/piece2/QuotesApi/) (minimal API) · [hello-cs](day-1/hello-cs/) · [hello-ts](day-1/hello-ts/)

1. **Separation of Concerns / Layered Architecture**: Controller → Service → Repository. Controllers deal only with HTTP, services hold business rules, and repositories handle data access.

2. **Dependency Injection (DI)**: Register interfaces in `Program.cs` and inject them through constructors. This keeps code loosely coupled and easy to mock in tests. Know the three lifetimes: `Transient`, `Scoped` and `Singleton`.

3. **Repository Pattern**: `IOrderRepository` / `IQuoteRepository` hide EF Core behind an interface, so business logic doesn't depend on the database.

4. **SOLID Principles**: Mainly *Single Responsibility* (breaking up the god method) and *Dependency Inversion* (depending on interfaces rather than concrete classes).

5. **Strategy Pattern**: Discount and tax rules moved out of `if/else` chains into separate strategy classes. New rules can be added without changing existing code (Open/Closed principle).

6. **DTOs vs Entities**: Requests and responses (`CreateOrderRequest`, `OrderResponse`) are kept separate from database models. This prevents over-posting and stops the API contract from leaking EF Core entities.

7. **Async/Await with EF Core**: Use `ToListAsync()`, `FirstOrDefaultAsync()` and `SaveChangesAsync()` instead of the synchronous calls inside async actions, which block threads.

8. **Global Exception Handling (Middleware)**: One central handler replaces empty `catch {}` blocks, maps custom exceptions (such as `OrderValidationException`) to proper status codes, and never exposes internal error details to clients.

9. **EF Core Code-First & Migrations**: `DbContext`, relationships, and `dotnet ef migrations add` / `database update` to evolve the schema.

10. **Unit vs Integration Testing**: Unit tests use xUnit and Moq with mocked dependencies. Integration tests use `WebApplicationFactory` and the EF Core InMemory database to test the full HTTP pipeline, and they run in CI with GitHub Actions.

### Bonus

- **DDD Aggregate / Encapsulation**: `Collection` uses private setters and enforces its rules inside the aggregate (a maximum of 50 items, no duplicates).
- **Minimal APIs**: endpoints are grouped through extension methods (`MapQuoteEndpoints()`).
- **Code smells**: god method, swallowed exceptions, off-by-one errors and null dereferences.

## Day 2 – Top 10 Interview Concepts

Projects: [QuotesApi](day-1/piece2/QuotesApi/) (DI, cancellation, domain modelling and JWT refresh token rotation)

1. **IClock Abstraction / Dependency Inversion**: Instead of directly using `DateTime.UtcNow`, create an `IClock` interface and inject it wherever time is required. This makes time-dependent logic easier to test and avoids tight coupling to the system clock.

2. **Fake Dependencies in Unit Testing**: Use fake implementations such as `FakeClock` to control time during tests. This makes tests predictable and independent of the actual system time.

3. **CancellationToken Propagation**: Pass `CancellationToken` through every asynchronous method that performs I/O. Flow it from the HTTP request through services and repositories into EF Core operations. This prevents unnecessary work when a client cancels a request.

4. **Cancellation Testing**: Use `CancellationTokenSource` to cancel an operation during a test. Verify that the operation respects cancellation and throws `OperationCanceledException`.

5. **Domain Invariants**: Business rules should be enforced inside domain entities rather than depending only on controllers. For example, `Collection` prevents empty names, more than 50 items, and duplicate QuoteIds.

6. **Anemic vs Rich Domain Model**: Anemic models mainly contain properties with public setters, while rich models encapsulate business rules and control state changes. For example, `Quote` validates its own Author and Text instead of relying entirely on the controller.

7. **Factory Method Pattern**: Use a static factory such as `Quote.Create(author, text)` to validate input before creating an entity. It returns either a valid Quote or a domain error, preventing invalid objects from being created through the public API.

8. **Encapsulation and Immutability**: Use private setters, private constructors, and controlled methods to protect entity state. For example, once a Quote is created, its Text cannot be modified. Soft deletion uses `Delete()` instead of physically removing the record.

9. **JWT Refresh Token Rotation & Reuse Detection**: When a refresh token is used, invalidate the old token and issue a new one. If an already-used token is reused, detect potential token theft and revoke the entire token family to prevent further unauthorized access.

10. **AI-Assisted Refactoring & Code Review**: AI tools like Claude Code can help refactor existing code, but developers must review the generated diff. Check business rules, unnecessary abstractions, existing functionality, and test results before accepting changes.

### Bonus

- **Testable Architecture**: Interfaces such as `IClock` make dependencies replaceable and allow isolated unit testing.
- **Soft Delete vs Hard Delete**: Soft delete marks a record as deleted using a flag instead of permanently removing it from the database.
- **Domain Errors**: Return meaningful domain errors from factory methods and map them to appropriate HTTP validation responses.
- **EF Core Backing Fields**: EF Core can populate private backing fields when materializing entities, allowing properties to remain immutable through the public API.
- **AI Code Review**: Understanding generated code is more important than simply accepting code that compiles.