
using System.Net;
using Xunit;
using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using System.Net.Http.Json;
using QuotesApi.Data;
using QuotesApi.Models;
using QuotesApi.Services.Auth;

namespace Tests.Authorization.Authorization;

public class QuoteAuthorizationTests
{
    // ---- can-delete-own-quote (custom requirement) ----

    [Fact]
    public async Task DeleteQuote_WhenUserIsNotOwner_Returns403Forbidden()
    {
        // Arrange: the user has quotes.write, but quote 100 belongs to
        // another-user-id, so only the ownership check can fail.
        using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();

        // Act
        var response = await client.DeleteAsync("/api/quotes/100");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    // ---- can-edit-quotes (claim-based policy) ----

    [Fact]
    public async Task CreateQuote_WhenUserLacksWriteScope_Returns403Forbidden()
    {
        // Arrange: signed in, but the token only has quotes.read.
        using var factory = new CustomWebApplicationFactory(
            scope: "quotes.read");
        using var client = factory.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync(
            "/api/quotes",
            new { author = "Test Author", text = "A valid quote text." });

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task CreateQuote_WhenUserHasWriteScope_Returns201Created()
    {
        // Arrange: the same request with quotes.write passes the policy.
        using var factory = new CustomWebApplicationFactory(
            scope: "quotes.read quotes.write");
        using var client = factory.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync(
            "/api/quotes",
            new { author = "Test Author", text = "A valid quote text." });

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task DeleteQuote_WhenOwnerLacksWriteScope_Returns403Forbidden()
    {
        // Arrange: the user owns quote 100, but has no quotes.write scope.
        using var factory = new CustomWebApplicationFactory(
            quoteOwnerId: "test-user-id",
            scope: "quotes.read");
        using var client = factory.CreateClient();

        // Act
        var response = await client.DeleteAsync("/api/quotes/100");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    // ---- authentication (401, not 403) ----

    [Fact]
    public async Task DeleteQuote_WhenUserIsAnonymous_Returns401Unauthorized()
    {
        using var factory = new CustomWebApplicationFactory(
            authenticate: false);

        using var client = factory.CreateClient();

        var response = await client.DeleteAsync("/api/quotes/100");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task DeleteQuote_WhenUserIsOwner_Returns204NoContent()
    {
        using var factory = new CustomWebApplicationFactory(
            quoteOwnerId: "test-user-id");

        using var client = factory.CreateClient();

        var response = await client.DeleteAsync("/api/quotes/100");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task DeleteQuote_WhenTokenIsExpired_Returns401Unauthorized()
    {
        // Arrange: Use real JWT authentication, not the fake test handler.
        using var factory = new CustomWebApplicationFactory(
            authenticate: false);

        using var client = factory.CreateClient();

        var configuration = factory.Services
            .GetRequiredService<IConfiguration>();

        var secretKey = Convert.FromBase64String(
            configuration["Jwt:SecretKey"]!);

        var signingKey = new SymmetricSecurityKey(secretKey);

        var credentials = new SigningCredentials(
            signingKey,
            SecurityAlgorithms.HmacSha256);

        // Create a correctly signed but expired token.
        var expiredToken = new JwtSecurityToken(
            issuer: configuration["Jwt:Issuer"],
            audience: configuration["Jwt:Audience"],
            notBefore: DateTime.UtcNow.AddMinutes(-20),
            expires: DateTime.UtcNow.AddMinutes(-10),
            signingCredentials: credentials);

        var token = new JwtSecurityTokenHandler()
            .WriteToken(expiredToken);

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", token);

        // Act
        var response = await client.DeleteAsync("/api/quotes/100");

        // Assert
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            response.StatusCode);
    }


    [Fact]
    public async Task Refresh_WhenTokenIsRevoked_Returns401Unauthorized()
    {
        // Arrange
        using var factory = new CustomWebApplicationFactory(
            authenticate: false);

        using var client = factory.CreateClient();

        var rawRefreshToken = $"test-revoked-{Guid.NewGuid()}";

        using (var scope = factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider
                .GetRequiredService<AppDbContext>();

            var tokenService = scope.ServiceProvider
                .GetRequiredService<IRefreshTokenService>();

            var user = new User
            {
                Email = $"test-{Guid.NewGuid()}@example.com",
                PasswordHash = "test-hash"
            };

            context.Users.Add(user);
            await context.SaveChangesAsync();

            var revokedToken = new RefreshToken
            {
                Token = tokenService.HashToken(rawRefreshToken),
                UserId = user.Id,
                FamilyId = Guid.NewGuid(),
                ExpiresAt = DateTime.UtcNow.AddDays(7),
                RevokedAt = DateTime.UtcNow
            };

            context.RefreshTokens.Add(revokedToken);
            await context.SaveChangesAsync();
        }

        // Act
        var response = await client.PostAsJsonAsync(
     "/api/auth/refresh",
     new { refresh_token = rawRefreshToken });

        // Assert
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            response.StatusCode);
    }


}
