# Day 3 — Authorization Policies and Claims Tests

## 1. Claim-Based Authorization Policy

**Policy:** `can-edit-quotes`

Checks whether the authenticated user has the `quotes.write` scope in their Entra ID claims.

**Program.cs**

```csharp
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("can-edit-quotes", policy =>
        policy.RequireAssertion(context =>
            context.User.FindAll(
                "http://schemas.microsoft.com/identity/claims/scope")
                .SelectMany(c => c.Value.Split(' '))
                .Contains("quotes.write")
        ));
});
```

Applied to protected endpoints:

```csharp
.RequireAuthorization("can-edit-quotes");
```

## 2. Custom Authorization Requirement

**Requirement:** `CanDeleteQuoteRequirement`

**File:** `Authorization/Requirements/CanDeleteQuoteRequirement.cs`

```csharp
using Microsoft.AspNetCore.Authorization;

namespace QuotesApi.Authorization.Requirements;

public class CanDeleteQuoteRequirement : IAuthorizationRequirement
{
}
```

## 3. Custom Authorization Handler

**File:** `Authorization/Handlers/CanDeleteQuoteHandler.cs`

```csharp
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using QuotesApi.Authorization.Requirements;
using QuotesApi.Repositories;

namespace QuotesApi.Authorization.Handlers;

public class CanDeleteQuoteHandler
    : AuthorizationHandler<CanDeleteQuoteRequirement, int>
{
    private readonly IQuoteRepository _repository;

    public CanDeleteQuoteHandler(IQuoteRepository repository)
    {
        _repository = repository;
    }

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        CanDeleteQuoteRequirement requirement,
        int quoteId)
    {
        var userId = context.User.FindFirstValue(
            "http://schemas.microsoft.com/identity/claims/objectidentifier");

        if (string.IsNullOrEmpty(userId))
            return;

        var quote = await _repository.GetByIdAsync(
            quoteId,
            CancellationToken.None);

        if (quote != null && quote.OwnerId == userId)
        {
            context.Succeed(requirement);
        }
    }
}
```

**Policy registration:**

```csharp
options.AddPolicy("can-delete-own-quote", policy =>
    policy.AddRequirements(new CanDeleteQuoteRequirement()));

builder.Services.AddScoped<
    IAuthorizationHandler,
    CanDeleteQuoteHandler>();
```

The DELETE endpoint performs resource-based authorization:

```csharp
var authorizationResult =
    await authorizationService.AuthorizeAsync(
        user,
        id,
        "can-delete-own-quote");

if (!authorizationResult.Succeeded)
{
    return Results.Forbid();
}
```

Users can delete their own quotes but cannot delete another user's quotes.

## 4. Automated Integration Test

**File:** `Tests.Authorization/Authorization/QuoteAuthorizationTests.cs`

```csharp
using System.Net;
using Xunit;

namespace Tests.Authorization.Authorization;

public class QuoteAuthorizationTests
{
    [Fact]
    public async Task DeleteQuote_WhenUserIsNotOwner_Returns403Forbidden()
    {
        // Arrange
        using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();

        // Act
        var response = await client.DeleteAsync("/api/quotes/100");

        // Assert
        Assert.Equal(
            HttpStatusCode.Forbidden,
            response.StatusCode);
    }
}
```

The integration test uses:
- `TestAuthHandler` to simulate an authenticated user.
- `CustomWebApplicationFactory` to configure the test API.
- `FakeQuoteRepository` to provide a quote owned by another user.

## 5. Test Results

**Command:**

```powershell
dotnet test
```

**Output:**

```text
Test summary: total: 1, failed: 0, succeeded: 1, skipped: 0, duration: 9.0s
Build succeeded in 12.8s
```

**Result:** 1 test passed, 0 failed.