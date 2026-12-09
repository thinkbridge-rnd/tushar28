# Day 3 — Integration Tests

[![Integration Tests](https://github.com/thinkbridge-rnd/tushar28/actions/workflows/day-3-integration-tests.yml/badge.svg?branch=main)](https://github.com/thinkbridge-rnd/tushar28/actions/workflows/day-3-integration-tests.yml)

**Stack:** xUnit · FluentAssertions · `WebApplicationFactory<Program>` · in-memory SQLite · fake `IClock`

| Test class | Covers | Tests |
|---|---|---|
| `Database/MigrationTests` | EF migrations applied on a fresh DB | 1 |
| `Quotes/QuoteEndpointTests` | `POST` / `GET` / `GET {id}` / `DELETE /api/quotes` | 8 |
| `Authentication/AuthEndpointTests` | `/api/auth/login`, `/refresh`, `/debug/tokens` | 2 |
| `Collections/CollectionEndpointTests` | all four `/api/collections` endpoints | 1 |

## 1. WebApplicationFactory Subclass

`Infrastructure/QuotesApiFactory.cs` swaps only the database and the clock; everything else runs the production code. A new factory, `HttpClient` and in-memory database is created for every test (in `IntegrationTestBase`'s constructor) and disposed after it, so no state is shared between tests.

```csharp
public sealed class QuotesApiFactory : WebApplicationFactory<Program>
{
    // Test-only 256-bit signing key, so tests never depend on
    // user-secrets (absent in CI). Not used outside the test host.
    public const string TestJwtSecretKey =
        "dGVzdC1vbmx5LXNpZ25pbmcta2V5LWZvci1jaS0zMi1ieXRlcyE=";

    // An in-memory SQLite database lives only as long as its connection
    // stays open, so the factory owns the connection for the test's lifetime.
    private readonly SqliteConnection _connection =
        new("DataSource=:memory:");

    public FakeClock Clock { get; } =
        new(new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc));

    public QuotesApiFactory()
    {
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Not "Development": skips the dev seed user and user-secrets.
        builder.UseEnvironment("Testing");
        builder.UseSetting("Jwt:SecretKey", TestJwtSecretKey);

        // Keep test output readable: only warnings and errors from the app.
        builder.UseSetting("Logging:LogLevel:Default", "Warning");

        builder.ConfigureTestServices(services =>
        {
            // Remove the file-based SQLite registration (EF Core 9+ keeps
            // the UseSqlite callback in IDbContextOptionsConfiguration).
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();

            services.AddDbContext<AppDbContext>(options =>
                options.UseSqlite(_connection));

            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(Clock);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
        {
            _connection.Dispose();
        }
    }
}
```

## 2. Integration Tests

### Happy path — authenticated create returns 201 and uses the fake clock

```csharp
[Fact]
public async Task CreateQuote_WithWriteScopeToken_Returns201AndUsesFakeClock()
{
    // Arrange
    AuthenticateAs(OwnerId);
    var request = new CreateQuoteRequest
    {
        Author = "Marcus Aurelius",
        Text = "The impediment to action advances action."
    };

    // Act
    var response = await Client.PostAsJsonAsync("/api/quotes", request);

    // Assert
    response.StatusCode.Should().Be(HttpStatusCode.Created);
    var created = await response.Content.ReadFromJsonAsync<QuoteResponse>();
    created!.Author.Should().Be("Marcus Aurelius");
    created.CreatedAt.Should().Be(Factory.Clock.UtcNow);

    // The Location header points at the public GET-by-id endpoint.
    Client.DefaultRequestHeaders.Authorization = null;
    var fetched = await Client.GetFromJsonAsync<QuoteResponse>(response.Headers.Location);
    fetched.Should().BeEquivalentTo(created);
}
```

### Error path — invalid body returns 400 ValidationProblemDetails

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

    await WithDbContextAsync(async db =>
        (await db.Quotes.CountAsync()).Should().Be(0));
}
```

`AuthenticateAs` attaches a real JWT signed with `TestJwtSecretKey` (`Infrastructure/TestTokens.cs`); the app validates it with its production JwtBearer setup — there is no fake auth handler.

## 3. Test Run Output — All Green

Command:

```powershell
dotnet test Quotes.Tests.Integration/Quotes.Tests.Integration.csproj --configuration Release --logger "console;verbosity=normal"
```

Output (FluentAssertions license notice and app warning logs omitted):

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

| Metric | Value |
|---|---|
| Total tests | 12 |
| Passed | **12** ✅ |
| Failed | 0 |
| Total time | **6.29 seconds** |

## GitHub Actions

Workflow: `.github/workflows/day-3-integration-tests.yml` — restores, builds and runs these integration tests on every change under `day-3/entra-id-authentication/`.
