using FluentAssertions;
using Microsoft.Extensions.Configuration;
using QuotesApi.Options;

namespace Quotes.Tests.Unit.Authentication;

public class JwtOptionsTests
{
    // 32 random bytes, Base64-encoded: the smallest key HMAC-SHA256 accepts.
    private static readonly string ValidKey = Convert.ToBase64String(new byte[32]);

    private static IConfiguration Config(
        string? secretKey = null,
        string? issuer = "QuotesApi",
        string? audience = "QuotesApiClient",
        string? expiryMinutes = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["Jwt:SecretKey"] = secretKey ?? ValidKey,
            ["Jwt:Issuer"] = issuer,
            ["Jwt:Audience"] = audience,
            ["Jwt:ExpiryMinutes"] = expiryMinutes,
        };

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    [Fact]
    public void FromConfiguration_WhenSettingsAreValid_ReturnsDecodedKeyIssuerAndAudience()
    {
        var options = JwtOptions.FromConfiguration(Config(expiryMinutes: "30"));

        options.SigningKey.Should().HaveCount(32);
        options.Issuer.Should().Be("QuotesApi");
        options.Audience.Should().Be("QuotesApiClient");
        options.ExpiryMinutes.Should().Be(30);
        options.ExpirySeconds.Should().Be(1800);
    }

    [Fact]
    public void FromConfiguration_WhenExpiryIsNotSet_DefaultsToFifteenMinutes()
    {
        var options = JwtOptions.FromConfiguration(Config());

        options.ExpiryMinutes.Should().Be(15);
        options.ExpirySeconds.Should().Be(900);
    }

    // appsettings.json ships with "SecretKey": "" — an empty key must be
    // reported as missing, not as a confusing "too short" error.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void FromConfiguration_WhenSecretKeyIsEmpty_ThrowsMissing(string secretKey)
    {
        var act = () => JwtOptions.FromConfiguration(Config(secretKey: secretKey));

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Jwt:SecretKey is missing.");
    }

    [Fact]
    public void FromConfiguration_WhenSecretKeyIsNotBase64_ThrowsClearError()
    {
        var act = () => JwtOptions.FromConfiguration(Config(secretKey: "not-base64!"));

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Jwt:SecretKey must be a Base64 string.");
    }

    [Fact]
    public void FromConfiguration_WhenSecretKeyIsShorterThan256Bits_Throws()
    {
        var weakKey = Convert.ToBase64String(new byte[31]);

        var act = () => JwtOptions.FromConfiguration(Config(secretKey: weakKey));

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Jwt:SecretKey must contain at least 256 bits.");
    }

    [Fact]
    public void FromConfiguration_WhenIssuerIsMissing_Throws()
    {
        var act = () => JwtOptions.FromConfiguration(Config(issuer: null));

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Jwt:Issuer is missing.");
    }

    [Fact]
    public void FromConfiguration_WhenAudienceIsMissing_Throws()
    {
        var act = () => JwtOptions.FromConfiguration(Config(audience: " "));

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Jwt:Audience is missing.");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    public void FromConfiguration_WhenExpiryIsNotPositive_Throws(string expiryMinutes)
    {
        var act = () => JwtOptions.FromConfiguration(Config(expiryMinutes: expiryMinutes));

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Jwt:ExpiryMinutes must be positive.");
    }
}
