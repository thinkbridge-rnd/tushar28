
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
}
