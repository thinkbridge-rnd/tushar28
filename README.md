# ThinkSchool – Learning Log

[![.NET Tests](https://github.com/iamtushar28/thinkbridge-thinkschool/actions/workflows/dotnet.yml/badge.svg)](https://github.com/iamtushar28/thinkbridge-thinkschool/actions/workflows/dotnet.yml)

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
