# Refactoring Notes — Orders API

## Objective

Refactor the existing `OrdersController` to improve maintainability, readability, testability, error handling, and separation of concerns without changing the intended business functionality.

The current implementation contains business logic, database operations, validation, calculations, notification handling, and HTTP response construction inside a single controller action.

The following code smells and potential bugs have been identified.

---

## 1. God Method / Too Many Responsibilities

**Problem:**

The `CreateOrder()` action handles almost everything:

- Request validation
- Customer verification
- Product verification
- Stock management
- Discount calculations
- Tax calculations
- Shipping calculations
- Credit limit verification
- Order creation
- Notification creation
- Order history retrieval
- Response construction

**Consequence:**

The method is difficult to understand, debug, maintain, and test. A small change in one business rule can affect unrelated functionality.

**Intended Fix:**

Move business logic into `OrderService`. Keep the controller responsible for receiving HTTP requests and returning HTTP responses.

---

## 2. Direct Database Access Inside Controller

**Problem:**

The controller directly accesses `AppDbContext` using `_context.Customers`, `_context.Products`, and `_context.Orders`.

**Consequence:**

The controller becomes tightly coupled to Entity Framework Core. Database logic cannot easily be tested independently or replaced.

**Intended Fix:**

Introduce an `IOrderRepository` interface and an `OrderRepository` implementation. Move database operations into the repository layer.

---

## 3. Empty Catch Blocks

**Problem:**

Multiple `catch { }` blocks silently swallow exceptions.

Examples:

- Customer retrieval
- Product retrieval
- Product update
- Order insertion
- Saving changes
- Notification creation

**Consequence:**

Database errors and unexpected failures are hidden. The application may continue processing with incomplete or invalid data.

**Intended Fix:**

Remove unnecessary try-catch blocks. Where recovery or translation is necessary, catch specific exceptions, log them, and handle or rethrow them appropriately.

---

## 4. Catching General Exception and Returning Internal Error Details

**Problem:**

The final catch block catches every `Exception` and returns `ex.Message` directly to the client.

**Consequence:**

Internal implementation details and potentially sensitive information may be exposed. Different errors are also treated identically.

**Intended Fix:**

Use centralized exception-handling middleware or an exception handler. Return appropriate HTTP status codes and safe error responses. Log unexpected exceptions on the server.

---

## 5. Synchronous EF Core Operations Inside Async Action

**Problem:**

The action is asynchronous, but database operations use synchronous methods:

- `FirstOrDefault()`
- `ToList()`
- `Count()`
- `SaveChanges()`

**Consequence:**

Database operations block request-processing threads unnecessarily and reduce scalability under concurrent workloads.

**Intended Fix:**

Use asynchronous EF Core methods:

- `FirstOrDefaultAsync()`
- `ToListAsync()`
- `CountAsync()`
- `SaveChangesAsync()`

Pass `CancellationToken` through the controller, service, and repository.

---

## 6. Returning `object` Instead of a Strongly Typed Response

**Problem:**

The controller declares:

`Task<object>`

It returns different anonymous objects for success and failure.

**Consequence:**

The API response contract is unclear. It becomes harder to document, test, maintain, and consume from frontend applications.

**Intended Fix:**

Create strongly typed request and response DTOs. Use `ActionResult<OrderResponse>` or appropriate typed API result patterns.

---

## 7. Business Logic Inside Controller

**Problem:**

Discount percentages, tax rates, shipping charges, credit limit rules, and order status assignments are implemented directly in the controller.

**Consequence:**

Business rules are mixed with HTTP concerns. Reusing or testing individual business operations becomes difficult.

**Intended Fix:**

Move order processing and business rules into `OrderService`. Keep the service independent of HTTP response construction.

---

## 8. No Separation Between Request Models and Database Entities

**Problem:**

The API directly accepts an `Order` entity from the request body.

**Consequence:**

Clients can potentially submit or manipulate server-managed fields such as:

- `TotalAmount`
- `OrderDate`
- `Status`
- `TrackingNumber`
- `PaymentStatus`

This creates an overposting and mass-assignment risk.

**Intended Fix:**

Create a `CreateOrderRequest` DTO containing only client-editable fields. Map validated request data into the database entity inside the service.

---

## 9. Repeated Validation Logic

**Problem:**

The controller contains many inline validation conditions for customer IDs, product IDs, quantities, shipping addresses, and payment methods.

**Consequence:**

The action becomes unnecessarily lengthy, and validation rules are difficult to reuse or maintain.

**Intended Fix:**

Use request DTO validation for basic input constraints and keep business-specific validation inside the service.

---

## 10. Possible Null Reference in Customer Response Construction

**Problem:**

The controller retrieves the customer again:

`var customerDetails = _context.Customers.FirstOrDefault(...)`

It then accesses:

`customerDetails.Id`

There is no null check before accessing the properties.

**Consequence:**

If the customer record is deleted or becomes unavailable between retrievals, the action can throw a `NullReferenceException`.

**Intended Fix:**

Avoid the unnecessary second customer query. Reuse the already retrieved customer entity or retrieve a properly projected response with appropriate null handling.

---

## 11. Null Order Items Are Silently Ignored

**Problem:**

Inside the foreach loop, null items are skipped using `continue`.

**Consequence:**

The API may accept an order containing invalid or incomplete items while silently ignoring part of the client's request.

**Intended Fix:**

Reject requests containing null order items with a clear validation error.

---

## 12. Incorrect Discount Calculation for Multiple Quantities

**Problem:**

The discount is calculated using:

`itemPrice * 0.10m`

or:

`itemPrice * 0.05m`

However, the item quantity is not included in the discount calculation.

**Consequence:**

For a quantity greater than one, the discount is calculated on only one unit instead of the total line value.

**Intended Fix:**

Calculate the discount based on the line subtotal:

`itemPrice * item.Quantity * discountPercentage`

Add unit tests for premium and bulk purchase discounts.

---

## 13. Duplicate Product Entries Can Cause Incorrect Stock Validation

**Problem:**

Each order item checks available stock independently.

For example, if stock is 10 and the request contains two entries for the same product with quantity 7 each, both entries can pass validation.

**Consequence:**

The application can accept an order requesting more stock than is available.

**Intended Fix:**

Aggregate requested quantities by product ID before validating stock. Validate the total requested quantity against available stock.

---

## 14. Database Operations Are Not Transactional

**Problem:**

The application updates product stock, inserts the order, saves changes, and creates a notification using separate operations and saves.

**Consequence:**

A failure between operations can leave inconsistent data. For example, an order might be saved while its notification is not created.

**Intended Fix:**

Use a database transaction for operations that must succeed or fail together. Save the order, stock changes, and notification atomically where appropriate.

---

## 15. Credit Limit Validation Uses Incomplete Order Amount

**Problem:**

The first credit limit check compares `totalAmount` with the customer's credit limit before adding tax and shipping charges.

**Consequence:**

An order may pass the first credit limit check even though its final payable amount exceeds the customer's available credit.

**Intended Fix:**

Calculate the final payable amount first and perform credit validation against the appropriate available credit, including outstanding balance.

---

## 16. Random Number Generation for Tracking and Invoice Numbers

**Problem:**

Tracking and invoice numbers are generated using `new Random().Next()`.

**Consequence:**

The generated numbers are not guaranteed to be unique. Collisions can cause duplicate identifiers and tracking problems.

**Intended Fix:**

Introduce a dedicated identifier-generation strategy with database-enforced uniqueness. Use an appropriate unique identifier or sequence-based approach.

---

## 17. Multiple Database Queries for Customer Information

**Problem:**

The controller retrieves the customer initially and then queries the same customer again when building the response.

It also independently queries order history and previous order count.

**Consequence:**

Unnecessary database round trips increase latency and make the code harder to maintain.

**Intended Fix:**

Reuse already available customer information and optimize order history retrieval. Use asynchronous projection queries where appropriate.

---

## 18. Magic Numbers and Hardcoded Business Rules

**Problem:**

The controller contains hardcoded values:

- 10% premium discount
- 5% bulk discount
- 18%, 5%, and 12% tax rates
- 50 and 30 shipping charges
- 2000 free-shipping threshold
- 100 maximum order quantity

**Consequence:**

Changing business rules requires modifying controller code. It is also difficult to understand what individual numeric values represent.

**Intended Fix:**

Move business rules into clearly named constants or configurable business settings. Keep calculations inside the service.

---

## 19. Use of `DateTime.Now`

**Problem:**

The controller uses `DateTime.Now` for order dates and timestamps.

**Consequence:**

Local server time can create inconsistencies across environments and make date-dependent unit tests difficult.

**Intended Fix:**

Use UTC timestamps through `DateTime.UtcNow` or inject `TimeProvider` for testable time-dependent logic.

---

## 20. Notification and Email Logic Mixed With Order Processing

**Problem:**

The controller creates notifications and prepares email messages directly inside the order creation action.

**Consequence:**

Order processing becomes dependent on unrelated notification and email responsibilities. Future notification changes will require modifying the controller.

**Intended Fix:**

Extract notification functionality into a separate notification service. Keep order creation focused on order processing.

---

# Refactoring Plan

The refactoring will introduce the following structure:

| Component | Responsibility |
|---|---|
| OrdersController | HTTP requests, responses, and status codes |
| IOrderService | Order processing contract |
| OrderService | Business rules and order calculations |
| IOrderRepository | Database operation contract |
| OrderRepository | EF Core queries and persistence |
| CreateOrderRequest | Incoming request data |
| OrderResponse | Typed API response |
| AppDbContext | Database configuration and entity sets |

## Testing Plan

The refactored implementation will include at least four automated tests.

### Unit Tests

1. Creating an order with valid items calculates the correct total.
2. Creating an order with insufficient stock is rejected.
3. Applying a premium customer discount calculates the correct discount for multiple quantities.

### Integration Test

4. Sending a valid POST `/api/orders` request returns HTTP 201 Created and the expected order response.

## Final Goal

The refactored implementation should:

- Preserve intended business functionality.
- Follow separation of concerns.
- Use Dependency Injection.
- Use asynchronous EF Core operations.
- Support cancellation tokens.
- Return strongly typed API responses.
- Handle exceptions safely.
- Maintain database consistency.
- Be independently testable.
- Have automated unit and integration test coverage.

The original implementation will be preserved in the `original/` directory for comparison with the refactored implementation.

## 5. Test Coverage and Regression Verification

### Test execution result

The refactored Order Management API currently has four passing tests.

| Test | Type | Result |
|---|---|---|
| `CreateOrder_ValidRequest_ReturnsCorrectTotal` | Unit | Passed |
| `CreateOrder_InsufficientStock_ThrowsException` | Unit | Passed |
| `CreateOrder_PremiumCustomer_CalculatesCorrectDiscount` | Unit | Passed |
| `CreateOrder_ValidRequest_Returns201AndPersistsOrder` | Integration | Passed |

**Latest test result:** 4 passed, 0 failed, 0 skipped.

### 5.1 Unit test coverage

**Test 1: Valid order calculation**

`CreateOrder_ValidRequest_ReturnsCorrectTotal`

Verifies that the service correctly calculates:
- Product subtotal
- Applicable tax
- Payment-method shipping charges
- Final order amount
- Product stock deduction

This protects against incorrect pricing calculations and accidental changes to order-processing logic.

**Test 2: Insufficient stock validation**

`CreateOrder_InsufficientStock_ThrowsException`

Verifies that:
- An order cannot be placed when requested quantity exceeds available stock.
- An `OrderValidationException` is thrown.
- Stock is not modified.
- Changes are rolled back.
- Database changes are not saved.

This protects against invalid orders and unintended inventory modifications.

**Test 3: Premium customer discount**

`CreateOrder_PremiumCustomer_CalculatesCorrectDiscount`

Verifies that a premium customer receives the correct 10% discount on the complete order-item subtotal.

Example:

- Product price: ₹100
- Quantity: 5
- Subtotal: ₹500
- Expected discount: ₹50

This protects against the legacy discount-calculation bug, where the discount was calculated using the individual product price rather than the complete line subtotal.

### 5.2 Integration test coverage

**Test: Create order and persist it**

`CreateOrder_ValidRequest_Returns201AndPersistsOrder`

Uses `WebApplicationFactory` to send an actual HTTP POST request to:

`POST /api/orders`

The test verifies:

1. The API returns HTTP 201 Created.
2. The response contains the generated order ID, tracking number, and invoice number.
3. The returned order contains the expected subtotal, discount, tax, shipping, and total.
4. The order is persisted in the database.
5. The order item is persisted.
6. Product stock is reduced correctly.
7. A customer notification is created.

This verifies that the controller, service, repository, and database context work together.

### 5.3 Legacy problems addressed by the refactoring

| Legacy problem | Refactoring / protection |
|---|---|
| Business logic inside controller | Moved into `OrderService` |
| Direct database access from controller | Moved into `OrderRepository` |
| Synchronous EF Core calls | Replaced with asynchronous operations |
| Empty exception handlers | Replaced with centralized exception handling |
| Returning anonymous objects | Introduced response DTOs |
| Inline validation | Centralized validation in service |
| Incorrect discount calculation | Corrected and covered by unit test |
| Incorrect stock validation for duplicate product entries | Grouped requested quantities by product ID |
| No transaction around order processing | Added transaction handling |
| Repeated database queries | Consolidated product retrieval |
| Magic numbers | Extracted business calculation rules into service logic |
| `DateTime.Now` usage | Replaced with `DateTime.UtcNow` |

### 5.4 Testing limitations and future improvements

The current tests establish that the refactored implementation behaves as expected for the covered scenarios. However, the original legacy controller has not yet been executed against these same tests, so we cannot claim that the test suite has demonstrated a complete before-and-after red/green comparison.

The integration test currently uses EF Core InMemory rather than SQL Server. It verifies application behavior and persistence within the test provider, but does not verify real SQL Server transaction behavior or relational constraints.

Additional tests worth implementing:

- Duplicate product IDs in one order.
- Inactive customer cannot place an order.
- Unavailable product cannot be ordered.
- Invalid payment method is rejected.
- Customer credit limit is enforced.
- Invalid or empty order items are rejected.
- Database rollback when an exception occurs during order creation.

### Conclusion

The refactoring has separated responsibilities into Controller, Service, and Repository layers. The current test suite provides initial regression protection for order calculations, stock validation, premium discounts, and the complete HTTP order-creation workflow.

Further edge-case testing and SQL Server integration testing will strengthen confidence in the implementation.