# Day 3 — Authorization policies and claims

[![Authorization Policies](https://github.com/thinkbridge-rnd/tushar28/actions/workflows/authorization-policies.yml/badge.svg?branch=main)](https://github.com/thinkbridge-rnd/tushar28/actions/workflows/authorization-policies.yml)

**Exercise:** paste two policies (one claim-based, one custom
`IAuthorizationRequirement`) and tests showing 403 when each policy fails.

| Deliverable | Where |
| --- | --- |
| Repo | https://github.com/thinkbridge-rnd/tushar28/tree/main/day-3/entra-id-authentication |
| Claim-based policy | [1. `can-edit-quotes`](#1-claim-based-policy-can-edit-quotes) |
| Custom requirement policy | [2. `can-delete-own-quote`](#2-custom-requirement-policy-can-delete-own-quote) |
| Where the policies are applied | [3. Where they are applied](#3-where-they-are-applied) |
| 403 tests | [4. Tests](#4-tests) |
| CI | [5. CI](#5-ci) |

**API:** the Quotes API, an ASP.NET Core 10 minimal API with Entra ID (JWT
bearer) authentication. Authentication answers "who": a valid token with
claims. Authorization answers "can they": the two policies below.

## 1. Claim-based policy: `can-edit-quotes`

The caller's token must have the `quotes.write` scope.

[QuotesApi/Program.cs:137-143](QuotesApi/Program.cs#L137-L143)

```csharp
options.AddPolicy("can-edit-quotes", policy =>
    policy.RequireAssertion(context =>
        context.User.FindAll(
            "http://schemas.microsoft.com/identity/claims/scope")
            .SelectMany(c => c.Value.Split(' '))
            .Contains("quotes.write")
    ));
```

Entra ID puts all scopes in one claim separated by spaces, for example
`"quotes.read quotes.write"`. `RequireClaim("scope", "quotes.write")` would
compare that whole string, so the policy splits it first.

## 2. Custom requirement policy: `can-delete-own-quote`

A user can delete their own quotes, but not anyone else's. Ownership lives in
the database, not in a claim, so this needs a custom requirement and handler.

**Requirement:** [QuotesApi/Authorization/Requirements/CanDeleteQuoteRequirement.cs](QuotesApi/Authorization/Requirements/CanDeleteQuoteRequirement.cs)

```csharp
public class CanDeleteQuoteRequirement : IAuthorizationRequirement
{
}
```

**Handler:** [QuotesApi/Authorization/Handlers/CanDeleteQuoteHandler.cs](QuotesApi/Authorization/Handlers/CanDeleteQuoteHandler.cs)

```csharp
public class CanDeleteQuoteHandler
    : AuthorizationHandler<CanDeleteQuoteRequirement, int>
{
    private readonly IQuoteRepository _repository;   // injected from DI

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

**Registration:** [QuotesApi/Program.cs:145-149](QuotesApi/Program.cs#L145-L149)

```csharp
options.AddPolicy("can-delete-own-quote", policy =>
    policy.AddRequirements(new CanDeleteQuoteRequirement()));

builder.Services.AddScoped<IAuthorizationHandler, CanDeleteQuoteHandler>();
```

## 3. Where they are applied

| Endpoint | Policy | Location |
| --- | --- | --- |
| `POST /api/quotes` | `can-edit-quotes` | [QuoteEndpointExtensions.cs:85](QuotesApi/Extensions/QuoteEndpointExtensions.cs#L85) |
| `DELETE /api/quotes/{id}` | `can-edit-quotes` | [QuoteEndpointExtensions.cs:253](QuotesApi/Extensions/QuoteEndpointExtensions.cs#L253) |
| `DELETE /api/quotes/{id}` | `can-delete-own-quote` | [QuoteEndpointExtensions.cs:214-228](QuotesApi/Extensions/QuoteEndpointExtensions.cs#L214-L228) |

`can-edit-quotes` is attached to the endpoint with
`.RequireAuthorization("can-edit-quotes")`. `can-delete-own-quote` needs the
quote id from the route, so the delete handler calls it directly (a
resource-based check):

```csharp
var authorizationResult =
    await authorizationService.AuthorizeAsync(user, id, "can-delete-own-quote");

if (!authorizationResult.Succeeded)
{
    return Results.Forbid();   // 403
}
```

## 4. Tests

[Tests.Authorization/Authorization/QuoteAuthorizationTests.cs](Tests.Authorization/Authorization/QuoteAuthorizationTests.cs)

Each test starts the API with `WebApplicationFactory` and signs in a fake user
whose scope and quote ownership the test chooses.

| Test | Scope | Owns quote? | Result | Policy that decides |
| --- | --- | --- | --- | --- |
| `CreateQuote_WhenUserLacksWriteScope_Returns403Forbidden` | `quotes.read` | — | **403** | `can-edit-quotes` fails |
| `DeleteQuote_WhenOwnerLacksWriteScope_Returns403Forbidden` | `quotes.read` | yes | **403** | `can-edit-quotes` fails |
| `DeleteQuote_WhenUserIsNotOwner_Returns403Forbidden` | `quotes.write` | no | **403** | `can-delete-own-quote` fails |
| `CreateQuote_WhenUserHasWriteScope_Returns201Created` | `quotes.write` | — | 201 | `can-edit-quotes` passes |
| `DeleteQuote_WhenUserIsOwner_Returns204NoContent` | `quotes.write` | yes | 204 | both pass |
| `DeleteQuote_WhenUserIsAnonymous_Returns401Unauthorized` | no token | — | 401 | authentication fails first |
| `DeleteQuote_WhenTokenIsExpired_Returns401Unauthorized` | expired JWT | — | 401 | authentication fails first |
| `Refresh_WhenTokenIsRevoked_Returns401Unauthorized` | revoked refresh token | — | 401 | authentication fails first |

The three 403 tests:

```csharp
[Fact]
public async Task CreateQuote_WhenUserLacksWriteScope_Returns403Forbidden()
{
    using var factory = new CustomWebApplicationFactory(scope: "quotes.read");
    using var client = factory.CreateClient();

    var response = await client.PostAsJsonAsync(
        "/api/quotes",
        new { author = "Test Author", text = "A valid quote text." });

    Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
}

[Fact]
public async Task DeleteQuote_WhenOwnerLacksWriteScope_Returns403Forbidden()
{
    using var factory = new CustomWebApplicationFactory(
        quoteOwnerId: "test-user-id",
        scope: "quotes.read");
    using var client = factory.CreateClient();

    var response = await client.DeleteAsync("/api/quotes/100");

    Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
}

[Fact]
public async Task DeleteQuote_WhenUserIsNotOwner_Returns403Forbidden()
{
    // Has quotes.write, but quote 100 belongs to "another-user-id".
    using var factory = new CustomWebApplicationFactory();
    using var client = factory.CreateClient();

    var response = await client.DeleteAsync("/api/quotes/100");

    Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
}
```

Test setup:

- [TestAuthHandler.cs](Tests.Authorization/Authentication/TestAuthHandler.cs):
  a fake sign-in with the claims `scope` (set per test, `quotes.write` by
  default) and `oid = test-user-id`.
- [CustomWebApplicationFactory.cs](Tests.Authorization/CustomWebApplicationFactory.cs):
  replaces the repository with a `FakeQuoteRepository` that holds quote 100.
  Its owner is `another-user-id` by default.

```bash
dotnet test day-3/entra-id-authentication/Tests.Authorization/Tests.Authorization.csproj
```

```text
Passed!  - Failed: 0, Passed: 8, Skipped: 0, Total: 8 - Tests.Authorization.dll (net10.0)
```

To check that the claim-policy tests really depend on the policy, I made
`can-edit-quotes` always pass for one run. Both of its 403 tests then failed.

## 5. CI

[authorization-policies.yml](../../.github/workflows/authorization-policies.yml)
runs only when something under `day-3/entra-id-authentication/` changes, or
when started by hand from the Actions tab. It runs these authorization tests,
then the API's unit, integration and SQL Server tests.

Runs: https://github.com/thinkbridge-rnd/tushar28/actions/workflows/authorization-policies.yml
