# QuotesApi

A RESTful Quotes API built using **ASP.NET Core Minimal APIs, .NET 10, Entity Framework Core, and SQLite**.

The project demonstrates clean separation of concerns, repository pattern, dependency injection, domain validation, cancellation-aware database operations, and centralized exception handling.

## Tech Stack

- .NET 10
- ASP.NET Core Minimal APIs
- Entity Framework Core 10
- SQLite
- Swagger / OpenAPI
- C#

## API Endpoints

### Quote Endpoints

| Method | Endpoint | Description |
|---|---|---|
| GET | `/api/quotes?page=1&size=10` | Get quotes with pagination |
| POST | `/api/quotes` | Create a quote |
| GET | `/api/quotes/{id}` | Get quote by ID |
| DELETE | `/api/quotes/{id}` | Delete a quote |

### Collection Endpoints

| Method | Endpoint | Description |
|---|---|---|
| POST | `/api/collections/` | Create a collection |
| GET | `/api/collections/` | Get all collections |
| POST | `/api/collections/{id}/items` | Add a quote to a collection |
| DELETE | `/api/collections/{id}/items/{quoteId}` | Remove a quote from a collection |

## Getting Started

### Prerequisites

- .NET 10 SDK
- Git