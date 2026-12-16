# Day 1 — Refactor a god-method controller

[![Refactor God-Method Controller](https://github.com/thinkbridge-rnd/tushar28/actions/workflows/refactor-god-method-controller.yml/badge.svg?branch=main)](https://github.com/thinkbridge-rnd/tushar28/actions/workflows/refactor-god-method-controller.yml)

**Exercise:** have an AI generate a deliberately bad `OrderController.cs`, then
write `REFACTOR_NOTES.md` with 10+ smells before changing anything. Refactor
into Controller / Service / Repository layers with DI, narrow exception
handling, async end to end with cancellation, and typed responses. Add 3 unit
tests and 1 integration test (`WebApplicationFactory`). Paste the repo URL, the
initial prompt, the original `OrderController.cs`, the `REFACTOR_NOTES.md`
content, and a CI badge or link showing the tests green.

| Deliverable | Where |
| --- | --- |
| Repo URL | https://github.com/thinkbridge-rnd/tushar28/tree/main/day-1/OrderManagement |
| Initial AI prompt | [1. Initial prompt](#1-initial-prompt) ([original/GENERATION_PROMPT.md](original/GENERATION_PROMPT.md)) |
| Original `OrderController.cs` | [original/OrderController.cs](original/OrderController.cs) (470 lines, untouched) |
| Refactor notes (20 smells) | [2. Refactor notes](#2-refactor-notes) ([REFACTOR_NOTES.md](REFACTOR_NOTES.md)) |
| Tests (3 unit + 1 integration) | [4. Tests](#4-tests) ([OrderManagement.Tests/](OrderManagement.Tests/)) |
| CI green | [5. CI](#5-ci) ([refactor-god-method-controller.yml](../../.github/workflows/refactor-god-method-controller.yml)) |

**Stack:** ASP.NET Core 11 Web API, EF Core 11 (SQL Server), xUnit, Moq,
EF Core InMemory, `WebApplicationFactory`.

## 1. Initial prompt

The prompt I gave the AI to generate the "before" code:

```text
Create a deliberately bad legacy-style OrderController.cs for an ASP.NET Core 10 Web API.

Requirements:

Around 300 lines of code.
One giant POST /api/orders action.
Mix business logic, EF Core database access, validation, and HTTP response shaping directly inside the action.
Use dependency injection only minimally.
Include four empty catch { } blocks that swallow exceptions.
Use synchronous EF Core calls such as ToList(), FirstOrDefault(), SaveChanges(), etc. inside an async action.
Return object instead of typed IActionResult/ActionResult responses.
No tests.
Include several realistic code smells.
Include at least two subtle bugs:
an off-by-one error
a possible null dereference
Make the code look like something a developer might realistically find in an old production codebase.
Do NOT refactor or improve the code.
Do NOT explain the smells.
Generate only the source code for OrderController.cs.
The code should be syntactically plausible ASP.NET Core 10 code and should reference EF Core and realistic Order/OrderItem models where necessary.
```

The output was saved as-is in
[original/OrderController.cs](original/OrderController.cs). The prompt asked
for ASP.NET Core 10, but the project runs on .NET 11, the SDK installed on my
machine. The smells don't depend on the version.

## 2. Refactor notes

[REFACTOR_NOTES.md](REFACTOR_NOTES.md) was written before any code changed.
Each smell has its problem, consequence and intended fix:

| # | Smell | # | Smell |
| ---: | --- | ---: | --- |
| 1 | God method / too many responsibilities | 11 | Null order items silently ignored |
| 2 | Direct database access in the controller | 12 | Discount ignores quantity (bug) |
| 3 | Empty `catch { }` blocks | 13 | Duplicate product lines bypass the stock check |
| 4 | Catching `Exception` and leaking error details | 14 | No transaction around the order |
| 5 | Synchronous EF Core calls in an async action | 15 | Credit limit checked against an incomplete amount |
| 6 | Returning `object` instead of a typed response | 16 | `Random` for tracking and invoice numbers |
| 7 | Business logic in the controller | 17 | Repeated customer queries |
| 8 | No request DTOs, only entities | 18 | Magic numbers and hardcoded rules |
| 9 | Repeated validation logic | 19 | `DateTime.Now` instead of UTC |
| 10 | Possible null dereference on the customer (bug) | 20 | Notification logic mixed into order processing |

## 3. Refactor

```text
HTTP → OrdersController → IOrderService → IOrderRepository → AppDbContext → SQL Server
```

- **Controller** ([OrdersController.cs](OrderManagement/Controllers/OrdersController.cs)):
  only the HTTP layer. It returns `ActionResult<OrderResponse>` (201 Created).
- **Service** ([OrderService.cs](OrderManagement/Services/OrderService.cs)):
  validation, pricing, discounts, stock and notifications.
- **Repository** ([OrderRepository.cs](OrderManagement/Repositories/OrderRepository.cs)):
  async EF Core calls and the transaction, all taking a `CancellationToken`.
- **Exceptions:** the four empty catches are gone. Business rule failures throw
  `OrderValidationException`, which maps to 400. The one remaining catch rolls
  back the transaction and rethrows. [GlobalExceptionHandler.cs](OrderManagement/Middleware/GlobalExceptionHandler.cs)
  logs unexpected errors and returns 500 without leaking details.
- **Bugs fixed:** the discount now applies to the whole line, duplicate products
  are grouped before the stock check, a missing customer is handled, and
  timestamps use `DateTime.UtcNow`.

## 4. Tests

| Test | Type | Checks |
| --- | --- | --- |
| `CreateOrder_ValidRequest_ReturnsCorrectTotal` | Unit | Subtotal, tax, shipping and total, stock deducted, saved once |
| `CreateOrder_InsufficientStock_ThrowsException` | Unit | `OrderValidationException` thrown, stock unchanged, rolled back, nothing saved |
| `CreateOrder_PremiumCustomer_CalculatesCorrectDiscount` | Unit | ₹100 × 5 for a premium customer gives a ₹50 discount. The original code gives ₹10 (smell 12) |
| `CreateOrder_ValidRequest_Returns201AndPersistsOrder` | Integration | A real `POST /api/orders` returns 201, and the order, items, stock and notification are persisted |

Files: [OrderServiceTests.cs](OrderManagement.Tests/UnitTests/OrderServiceTests.cs),
[CustomWebApplicationFactory.cs](OrderManagement.Tests/IntegrationTests/CustomWebApplicationFactory.cs),
[OrderIntegrationTests.cs](OrderManagement.Tests/IntegrationTests/OrderIntegrationTests.cs).

```bash
dotnet test day-1/OrderManagement/OrderManagement.Tests/OrderManagement.Tests.csproj
```

```text
Passed!  - Failed: 0, Passed: 4, Skipped: 0, Total: 4 - OrderManagement.Tests.dll (net11.0)
```

The tests call the new service and DTOs, which don't exist in the original
controller, so they were not run against it. The "original gives ₹10" claim
comes from reading the original code (`itemPrice * 0.10m`, without the
quantity).

## 5. CI

[refactor-god-method-controller.yml](../../.github/workflows/refactor-god-method-controller.yml)
runs only when something under `day-1/OrderManagement/` changes. You can also
start it by hand from the Actions tab. It builds and runs the 4 tests on
.NET 11.

Runs: https://github.com/thinkbridge-rnd/tushar28/actions/workflows/refactor-god-method-controller.yml
