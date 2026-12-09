using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Quotes.Tests.Integration.SqlServer.Infrastructure;
using QuotesApi.DTOs.Auth;

namespace Quotes.Tests.Integration.SqlServer.Smoke;

/// <summary>
/// Login and refresh-token rotation on SQL Server. RefreshAsync runs
/// inside an explicit transaction, so this also exercises SQL Server
/// transactions, not just single statements.
/// </summary>
public class AuthSmokeTests(SqlServerFixture fixture) : SqlServerTestBase(fixture)
{
    private const string Email = "reader@test.local";
    private const string Password = "Correct-Horse-Battery-1!";

    [Fact]
    public async Task Login_WithCorrectPassword_Returns200AndStoresRefreshToken()
    {
        // Arrange
        await SeedUserAsync(Email, Password);

        // Act
        var response = await Client.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest(Email, Password));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<LoginResponse>();
        body!.AccessToken.Should().NotBeNullOrEmpty();
        body.RefreshToken.Should().NotBeNullOrEmpty();

        await WithDbContextAsync(async db =>
            (await db.RefreshTokens.CountAsync()).Should().Be(1));
    }

    [Fact]
    public async Task Refresh_WhenRotatedTokenIsReplayed_RevokesWholeFamily()
    {
        // Arrange: log in, then rotate the refresh token once.
        await SeedUserAsync(Email, Password);

        var login = await Client.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest(Email, Password));
        var first = await login.Content.ReadFromJsonAsync<LoginResponse>();

        var rotate = await Client.PostAsJsonAsync(
            "/api/auth/refresh", new RefreshRequest(first!.RefreshToken));
        rotate.StatusCode.Should().Be(HttpStatusCode.OK);
        var second = await rotate.Content.ReadFromJsonAsync<LoginResponse>();

        // Act: replay the already-rotated token.
        var replay = await Client.PostAsJsonAsync(
            "/api/auth/refresh", new RefreshRequest(first.RefreshToken));

        // Assert: reuse is rejected and the newer token is revoked too.
        replay.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var afterReuse = await Client.PostAsJsonAsync(
            "/api/auth/refresh", new RefreshRequest(second!.RefreshToken));
        afterReuse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        await WithDbContextAsync(async db =>
        {
            var tokens = await db.RefreshTokens.ToListAsync();
            tokens.Should().HaveCount(2)
                .And.OnlyContain(t => t.RevokedAt == Factory.Clock.UtcNow);
        });
    }
}
