using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.DTOs.Auth;

namespace Quotes.Tests.Integration.Authentication;

public class AuthEndpointTests : IntegrationTestBase
{
    private const string Email = "reader@test.local";
    private const string Password = "Correct-Horse-Battery-1!";

    [Fact]
    public async Task Login_WithWrongPassword_Returns401()
    {
        // Arrange
        await SeedUserAsync(Email, Password);

        // Act
        var response = await Client.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest(Email, "wrong-password"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_WhenRotatedTokenIsReplayed_Returns401AndRevokesWholeFamily()
    {
        // Arrange: log in, then rotate the refresh token once.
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

        // Act: replay the already-rotated token.
        var replay = await Client.PostAsJsonAsync(
            "/api/auth/refresh", new RefreshRequest(first.RefreshToken));

        // Assert: reuse is rejected and the newer token is revoked too.
        replay.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var afterReuse = await Client.PostAsJsonAsync(
            "/api/auth/refresh", new RefreshRequest(second.RefreshToken));
        afterReuse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var tokens = await Client.GetFromJsonAsync<List<TokenRow>>("/api/auth/debug/tokens");
        tokens.Should().HaveCount(2)
            .And.OnlyContain(t => t.RevokedAt == Factory.Clock.UtcNow);
    }

    private sealed record TokenRow(
        [property: JsonPropertyName("revokedAt")] DateTime? RevokedAt);
}
