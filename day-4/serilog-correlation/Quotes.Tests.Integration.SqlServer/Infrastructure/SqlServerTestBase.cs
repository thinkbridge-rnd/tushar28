using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Data;
using QuotesApi.Models;

namespace Quotes.Tests.Integration.SqlServer.Infrastructure;

/// <summary>
/// Base class for every SQL Server test.
///
/// The container and the API host are shared (see SqlServerFixture), so
/// before each test this class:
///   - empties every table with Respawn,
///   - puts the fake clock back to its default time,
///   - creates a fresh HttpClient (no auth header left over).
/// Each test then seeds exactly the data it needs.
/// </summary>
[Collection(SqlServerCollection.Name)]
public abstract class SqlServerTestBase : IAsyncLifetime
{
    protected SqlServerTestBase(SqlServerFixture fixture)
    {
        Fixture = fixture;
    }

    protected SqlServerFixture Fixture { get; }

    protected SqlServerQuotesApiFactory Factory => Fixture.Factory;

    protected HttpClient Client { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await Fixture.ResetDatabaseAsync();
        Factory.Clock.UtcNow = SqlServerQuotesApiFactory.DefaultNow;
        Client = Factory.CreateClient();
    }

    public Task DisposeAsync()
    {
        Client.Dispose();
        return Task.CompletedTask;
    }

    protected void AuthenticateAs(string objectId, string? scope = TestTokens.WriteScope)
    {
        Client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TestTokens.Create(objectId, scope));
    }

    protected async Task<Quote> SeedQuoteAsync(
        string ownerId,
        string author = "Seneca",
        string text = "Luck is what happens when preparation meets opportunity.",
        DateTime? createdAt = null)
    {
        var quote = new Quote
        {
            Author = author,
            Text = text,
            OwnerId = ownerId,
            CreatedAt = createdAt ?? Factory.Clock.UtcNow
        };

        await WithDbContextAsync(async db =>
        {
            db.Quotes.Add(quote);
            await db.SaveChangesAsync();
        });

        return quote;
    }

    protected Task SeedUserAsync(string email, string password)
    {
        return WithDbContextAsync(async db =>
        {
            db.Users.Add(new User
            {
                Email = email,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(password)
            });
            await db.SaveChangesAsync();
        });
    }

    /// <summary>
    /// Runs code against a fresh AppDbContext from the API's own container,
    /// i.e. the SqlServerAppDbContext the app itself uses.
    /// </summary>
    protected async Task WithDbContextAsync(Func<AppDbContext, Task> action)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await action(db);
    }
}
