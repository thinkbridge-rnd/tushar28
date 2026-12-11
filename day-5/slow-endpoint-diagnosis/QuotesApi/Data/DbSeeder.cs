
using Microsoft.EntityFrameworkCore;
using QuotesApi.Models;

namespace QuotesApi.Data;

public static class DbSeeder
{
    public static async Task SeedUserAsync(
        AppDbContext context,
        IConfiguration configuration)
    {
        var email = configuration["SeedUser:Email"]
            ?? throw new InvalidOperationException(
                "Seed user email is missing.");

        var password = configuration["SeedUser:Password"]
            ?? throw new InvalidOperationException(
                "Seed user password is missing.");

        email = email.Trim().ToLowerInvariant();

        var existingUser = await context.Users
            .AnyAsync(x => x.Email == email);

        if (existingUser)
            return;

        var user = new User
        {
            Email = email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password)
        };

        context.Users.Add(user);

        await context.SaveChangesAsync();
    }

    public const string DemoCollectionName = "Day 5 demo";

    /// <summary>
    /// Development only: one collection holding 50 quotes (the most a
    /// collection allows), so GET /api/collections/{id} has real work to
    /// trace. Creating quotes through the API needs an Entra token.
    /// </summary>
    public static async Task SeedDemoCollectionAsync(AppDbContext context)
    {
        if (await context.Collections.AnyAsync(x => x.Name == DemoCollectionName))
            return;

        var quotes = Enumerable.Range(1, 50)
            .Select(i => new Quote
            {
                Author = "Seneca",
                Text = $"Demo quote number {i}: we suffer more in imagination than in reality.",
                OwnerId = "demo-owner",
                CreatedAt = DateTime.UtcNow
            })
            .ToList();

        context.Quotes.AddRange(quotes);
        await context.SaveChangesAsync();

        var collection = new Collection(DemoCollectionName, ownerId: 1);

        foreach (var quote in quotes)
        {
            collection.AddItem(quote.Id);
        }

        context.Collections.Add(collection);
        await context.SaveChangesAsync();
    }
}
