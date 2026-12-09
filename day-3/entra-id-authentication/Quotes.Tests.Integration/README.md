# Day 3 — Integration Tests

[![Integration Tests](https://github.com/thinkbridge-rnd/tushar28/actions/workflows/day-3-integration-tests.yml/badge.svg?branch=main)](https://github.com/thinkbridge-rnd/tushar28/actions/workflows/day-3-integration-tests.yml)

**Stack:** xUnit · FluentAssertions · `WebApplicationFactory<Program>` · in-memory SQLite

The real QuotesApi starts in memory for every test. Only two things are replaced:

| Replaced | With | Where |
|---|---|---|
| `AppDbContext` (file `quotes.db`) | In-memory SQLite connection, one per test | `Infrastructure/QuotesApiFactory.cs` |
| `IClock` (`SystemClock`) | `FakeClock` fixed at 2026-12-09 10:00 UTC | `Infrastructure/FakeClock.cs` |

Everything else is the production code: routing, JwtBearer authentication, authorization policies, validation, `ExceptionMiddleware` and `Database.MigrateAsync()` in `Program.cs`. The tests sign their JWTs with a test-only key (`Infrastructure/TestTokens.cs`), and the app checks them with its own JwtBearer settings. There is no fake auth handler.

## Isolation

- xUnit creates a new test class instance for each test. `IntegrationTestBase` creates a new factory and `HttpClient` in its constructor and disposes them in `Dispose()`.
- Each factory opens its own `DataSource=:memory:` connection. The database exists only while that connection is open, so each test starts with a fresh database with migrations applied, and the database is gone when the test ends.
- The environment is `Testing`, so the Development seed user is never inserted.

## 1. Tests (12)

| Test class | Test | Endpoint | Path |
|---|---|---|---|
| `Database/MigrationTests` | `Startup_OnFreshDatabase_AppliesEveryMigrationAndStartsEmpty` | — (startup) | EF migrations |
| `Quotes/QuoteEndpointTests` | `CreateQuote_WithWriteScopeToken_Returns201AndUsesFakeClock` | `POST /api/quotes`, `GET /api/quotes/{id}` | success |
| | `CreateQuote_WithoutToken_Returns401` | `POST /api/quotes` | no token |
| | `CreateQuote_WithTokenMissingWriteScope_Returns403` | `POST /api/quotes` | wrong scope |
| | `CreateQuote_WithInvalidBody_Returns400ValidationProblemDetails` | `POST /api/quotes` | ProblemDetails |
| | `GetQuotes_WithToken_ReturnsRequestedPageNewestFirst` | `GET /api/quotes` | success |
| | `GetQuoteById_WhenQuoteDoesNotExist_Returns404` | `GET /api/quotes/{id}` | not found |
| | `DeleteQuote_ByOwner_Returns204AndRemovesQuote` | `DELETE /api/quotes/{id}` | success |
| | `DeleteQuote_ByAnotherUser_Returns403AndKeepsQuote` | `DELETE /api/quotes/{id}` | not owner |
| `Authentication/AuthEndpointTests` | `Login_WithWrongPassword_Returns401` | `POST /api/auth/login` | failure |
| | `Refresh_WhenRotatedTokenIsReplayed_Returns401AndRevokesWholeFamily` | `POST /api/auth/login`, `POST /api/auth/refresh`, `GET /api/auth/debug/tokens` | success, then reuse detection |
| `Collections/CollectionEndpointTests` | `Collection_CreateAddListRemove_EnforcesNoDuplicateItems` | all four `/api/collections` endpoints | success + ProblemDetails |

## 2. Sample Tests

### Sample 1 — Auth required, with and without a token

```csharp
[Fact]
public async Task CreateQuote_WithoutToken_Returns401()
{
    // Arrange
    var request = new CreateQuoteRequest
    {
        Author = "Marcus Aurelius",
        Text = "The impediment to action advances action."
    };

    // Act
    var response = await Client.PostAsJsonAsync("/api/quotes", request);

    // Assert
    response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
}
```

### Sample 2 — Validation returns ProblemDetails

```csharp
[Fact]
public async Task CreateQuote_WithInvalidBody_Returns400ValidationProblemDetails()
{
    // Arrange
    AuthenticateAs(OwnerId);
    var request = new CreateQuoteRequest { Author = "", Text = "abc" };

    // Act
    var response = await Client.PostAsJsonAsync("/api/quotes", request);

    // Assert
    response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    response.Content.Headers.ContentType!.MediaType
        .Should().Be("application/problem+json");

    var problem = await response.Content
        .ReadFromJsonAsync<HttpValidationProblemDetails>();
    problem!.Status.Should().Be(400);
    problem.Errors.Should().ContainKey("Author")
        .WhoseValue.Should().Equal("Author is required.");
    problem.Errors.Should().ContainKey("Text");
}
```

### Sample 3 — Swapping the database and the clock

```csharp
builder.ConfigureTestServices(services =>
{
    services.RemoveAll<DbContextOptions<AppDbContext>>();
    services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();

    services.AddDbContext<AppDbContext>(options =>
        options.UseSqlite(_connection));   // DataSource=:memory:, one per test

    services.RemoveAll<IClock>();
    services.AddSingleton<IClock>(Clock);  // FakeClock
});
```

## 3. Test Run Output — All Green

Command:

```powershell
dotnet test Quotes.Tests.Integration/Quotes.Tests.Integration.csproj --configuration Release --logger "console;verbosity=normal"
```

Output (FluentAssertions license notice and app warning logs left out):

```text
[xUnit.net 00:00:00.00] xUnit.net VSTest Adapter v3.1.5+1b188a7b0a (64-bit .NET 10.0.15)
[xUnit.net 00:00:00.42]   Discovering: Quotes.Tests.Integration
[xUnit.net 00:00:00.49]   Discovered:  Quotes.Tests.Integration
[xUnit.net 00:00:00.54]   Starting:    Quotes.Tests.Integration
  Passed Quotes.Tests.Integration.Database.MigrationTests.Startup_OnFreshDatabase_AppliesEveryMigrationAndStartsEmpty [2 s]
  Passed Quotes.Tests.Integration.Quotes.QuoteEndpointTests.DeleteQuote_ByAnotherUser_Returns403AndKeepsQuote [2 s]
  Passed Quotes.Tests.Integration.Quotes.QuoteEndpointTests.DeleteQuote_ByOwner_Returns204AndRemovesQuote [244 ms]
  Passed Quotes.Tests.Integration.Collections.CollectionEndpointTests.Collection_CreateAddListRemove_EnforcesNoDuplicateItems [3 s]
  Passed Quotes.Tests.Integration.Authentication.AuthEndpointTests.Login_WithWrongPassword_Returns401 [3 s]
  Passed Quotes.Tests.Integration.Quotes.QuoteEndpointTests.GetQuotes_WithToken_ReturnsRequestedPageNewestFirst [209 ms]
  Passed Quotes.Tests.Integration.Quotes.QuoteEndpointTests.CreateQuote_WithoutToken_Returns401 [118 ms]
  Passed Quotes.Tests.Integration.Quotes.QuoteEndpointTests.GetQuoteById_WhenQuoteDoesNotExist_Returns404 [129 ms]
  Passed Quotes.Tests.Integration.Quotes.QuoteEndpointTests.CreateQuote_WithTokenMissingWriteScope_Returns403 [115 ms]
  Passed Quotes.Tests.Integration.Quotes.QuoteEndpointTests.CreateQuote_WithWriteScopeToken_Returns201AndUsesFakeClock [204 ms]
[xUnit.net 00:00:04.82]   Finished:    Quotes.Tests.Integration
  Passed Quotes.Tests.Integration.Quotes.QuoteEndpointTests.CreateQuote_WithInvalidBody_Returns400ValidationProblemDetails [150 ms]
  Passed Quotes.Tests.Integration.Authentication.AuthEndpointTests.Refresh_WhenRotatedTokenIsReplayed_Returns401AndRevokesWholeFamily [1 s]
Test Run Successful.
Total tests: 12
     Passed: 12
 Total time: 6.2906 Seconds
```

## 4. Total Time

| Metric | Value |
|---|---|
| Total tests | 12 |
| Passed | **12** ✅ |
| Failed | 0 |
| Total time | **6.29 seconds** |

## GitHub Actions

Workflow: `.github/workflows/day-3-integration-tests.yml` restores, builds and runs these integration tests on every change under `day-3/entra-id-authentication/`. It runs separately from the unit tests and the authorization tests.
