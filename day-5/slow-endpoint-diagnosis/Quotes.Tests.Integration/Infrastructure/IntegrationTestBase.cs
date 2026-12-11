using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Data;
using QuotesApi.Models;

namespace Quotes.Tests.Integration.Infrastructure;

/// <summary>
/// xUnit creates a new instance of the test class for every test,
/// so each test gets its own factory, HttpClient and in-memory database.
/// Nothing is shared between tests.
/// </summary>
public abstract class IntegrationTestBase : IDisposable
{
    protected IntegrationTestBase()
    {
        Factory = new QuotesApiFactory();

        // Creating the client starts the host, which runs
        // Program.cs — including Database.MigrateAsync().
        Client = Factory.CreateClient();
    }

    protected QuotesApiFactory Factory { get; }

    protected HttpClient Client { get; }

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

    protected async Task WithDbContextAsync(Func<AppDbContext, Task> action)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await action(db);
    }

    public void Dispose()
    {
        Client.Dispose();
        Factory.Dispose();
        GC.SuppressFinalize(this);
    }
}
