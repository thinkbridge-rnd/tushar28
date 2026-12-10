# Order Management API – Legacy Code Refactoring

[![CI](https://github.com/thinkbridge-rnd/tushar28/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/thinkbridge-rnd/tushar28/actions/workflows/ci.yml)

## Overview

This project focuses on refactoring a deliberately poorly designed legacy ASP.NET Core Web API controller into a cleaner, maintainable and testable architecture.

The original implementation contained business logic, database operations, validation, and HTTP response handling inside one large controller action.

The objective was to identify code smells, improve separation of concerns, introduce proper exception handling, and add automated tests to verify the application behavior.

## Tech Stack

- C#
- ASP.NET Core 11 Web API
- Entity Framework Core 11
- SQL Server
- xUnit
- Moq
- EF Core InMemory
- WebApplicationFactory
- GitHub Actions

## Project Structure

```text
OrderManagement/
│
├── original/
│   ├── OrderController.cs
│   └── GENERATION_PROMPT.md
│
├── Controllers/
│   └── OrdersController.cs
│
├── Services/
│   ├── IOrderService.cs
│   ├── OrderService.cs
│   └── OrderValidationException.cs
│
├── Repositories/
│   ├── IOrderRepository.cs
│   └── OrderRepository.cs
│
├── Models/
├── DTOs/
├── Data/
├── Middleware/
│
├── OrderManagement.Tests/
│   ├── UnitTests/
│   │   ├── OrderServiceTests.cs
│   │
│   └── IntegrationTests/
│       ├── CustomWebApplicationFactory.cs
│       └── OrderIntegrationTests.cs
│
└── REFACTOR_NOTES.md
```

## Refactoring Highlights

The original legacy controller had several design and implementation problems.

The following improvements were made:

- Separated controller, service, and repository responsibilities.
- Moved business logic from the controller into the service layer.
- Moved Entity Framework Core database operations into the repository.
- Replaced synchronous database operations with asynchronous EF Core methods.
- Replaced empty exception handlers with centralized exception handling.
- Introduced request and response DTOs.
- Centralized business validation.
- Corrected premium and bulk discount calculations.
- Fixed duplicate product quantity validation and stock deduction.
- Added database transaction handling for order processing.
- Replaced `DateTime.Now` with `DateTime.UtcNow`.
- Improved tracking number and invoice number generation.

## Architecture

The refactored application follows a layered architecture.

```text
HTTP Request
     |
     v
OrdersController
     |
     v
OrderService
     |
     v
IOrderRepository
     |
     v
OrderRepository
     |
     v
AppDbContext
     |
     v
SQL Server
```

**Controller:** Handles HTTP requests and responses.

**Service:** Contains business rules, validation, and order calculations.

**Repository:** Handles database operations using Entity Framework Core.

**Global Exception Handler:** Handles application exceptions centrally and returns appropriate HTTP responses.

## API Endpoint

| Method | Endpoint | Description |
|---|---|---|
| POST | `/api/orders` | Create a new order |

## Testing

Automated tests were implemented using xUnit, Moq, EF Core InMemory, and WebApplicationFactory.

### Unit Tests

- Valid order calculation.
- Insufficient stock validation.
- Premium customer discount calculation.
- Legacy controller characterization test for the original discount calculation bug.

### Integration Test

- Creates an order through the HTTP API.
- Verifies the HTTP response.
- Verifies order and order-item persistence.
- Verifies product stock deduction.
- Verifies customer notification creation.

### Test Execution

Run all tests using:

```bash
dotnet test
```

The refactored implementation has been verified with:

**4 refactored tests passing.**

The legacy characterization test demonstrates the incorrect discount calculation in the original controller.

Note: The integration test uses EF Core InMemory. It verifies application behavior and persistence but does not validate actual SQL Server transaction behavior.

## CI – Continuous Integration

GitHub Actions is configured to automatically:

1. Restore project dependencies.
2. Build the application.
3. Execute automated tests.

Workflow configuration:

`.github/workflows/ci.yml` (repo-wide CI for day-1, day-2 and day-3)

[View GitHub Actions](https://github.com/thinkbridge-rnd/tushar28/actions/workflows/ci.yml)

## Assignment Deliverables

| Deliverable | File |
|---|---|
| Initial AI generation prompt | `original/GENERATION_PROMPT.md` |
| Original legacy controller | `original/OrderController.cs` |
| Refactoring documentation | `REFACTOR_NOTES.md` |
| Refactored implementation | Controllers, Services, Repositories |
| Unit and integration tests | `OrderManagement.Tests/` |
| CI workflow | `.github/workflows/ci.yml` |

## Author

**Tushar Suryawanshi**

GitHub: [@iamtushar28](https://github.com/iamtushar28)

Repository: [thinkbridge-thinkschool](https://github.com/iamtushar28/thinkbridge-thinkschool)
