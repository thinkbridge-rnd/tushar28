using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.DTOs.Auth;

namespace Quotes.Tests.Integration.Authentication;

public class AuthEndpointTests : IntegrationTestBase
{
    private const string Email = "reader@test.local";
    private const string Password = "Correct-Horse-Battery-1!";

    [Fact]
    public async Task Login_WithValidCredentials_IssuesTokenMatchingConfiguredIssuerAudienceAndLifetime()
    {
        await SeedUserAsync(Email, Password);

        var response = await Client.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest(Email, Password));

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await response.Content.ReadFromJsonAsync<LoginResponse>();
        body!.ExpiresIn.Should().Be(15 * 60);

        var token = new JwtSecurityTokenHandler().ReadJwtToken(body.AccessToken);
        token.Issuer.Should().Be("QuotesApi");
        token.Audiences.Should().ContainSingle().Which.Should().Be("QuotesApiClient");
        (token.ValidTo - token.ValidFrom).TotalSeconds.Should().Be(body.ExpiresIn);
    }

    [Fact]
    public async Task Login_WithWrongPassword_Returns401()
    {
        await SeedUserAsync(Email, Password);

        var response = await Client.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest(Email, "wrong-password"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("", Password)]
    [InlineData(Email, "")]
    [InlineData("   ", "   ")]
    public async Task Login_WithBlankEmailOrPassword_Returns400(string email, string password)
    {
        var response = await Client.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest(email, password));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Refresh_WithBlankToken_Returns400(string refreshToken)
    {
        var response = await Client.PostAsJsonAsync(
            "/api/auth/refresh", new RefreshRequest(refreshToken));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Refresh_WithUnknownToken_Returns401()
    {
        await SeedUserAsync(Email, Password);

        var response = await Client.PostAsJsonAsync(
            "/api/auth/refresh", new RefreshRequest("not-a-token-we-ever-issued"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_WhenRotatedTokenIsReplayed_Returns401AndRevokesWholeFamily()
    {
        await SeedUserAsync(Email, Password);

        var login = await Client.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest(Email, Password));
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var first = await login.Content.ReadFromJsonAsync<LoginResponse>();

        var rotate = await Client.PostAsJsonAsync(
            "/api/auth/refresh", new RefreshRequest(first!.RefreshToken));
        rotate.StatusCode.Should().Be(HttpStatusCode.OK);
        var second = await rotate.Content.ReadFromJsonAsync<LoginResponse>();
        second!.RefreshToken.Should().NotBe(first.RefreshToken);

        var replay = await Client.PostAsJsonAsync(
            "/api/auth/refresh", new RefreshRequest(first.RefreshToken));

        replay.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var afterReuse = await Client.PostAsJsonAsync(
            "/api/auth/refresh", new RefreshRequest(second.RefreshToken));
        afterReuse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        await WithDbContextAsync(async db =>
        {
            var tokens = await db.RefreshTokens.ToListAsync();
            tokens.Should().HaveCount(2)
                .And.OnlyContain(t => t.RevokedAt == Factory.Clock.UtcNow);
        });
    }

    // Regression guard: a debug endpoint once exposed refresh-token metadata to anonymous callers.
    [Fact]
    public async Task DebugTokensEndpoint_DoesNotExist()
    {
        var response = await Client.GetAsync("/api/auth/debug/tokens");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
