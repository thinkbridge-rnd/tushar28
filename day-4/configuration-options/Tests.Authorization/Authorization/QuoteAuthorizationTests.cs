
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
    [Fact]
    public async Task DeleteQuote_WhenUserIsNotOwner_Returns403Forbidden()
    {
        // Arrange
        using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();

        // Act
        var response = await client.DeleteAsync("/api/quotes/100");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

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
            configuration["Jwt:SigningKey"]!);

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
