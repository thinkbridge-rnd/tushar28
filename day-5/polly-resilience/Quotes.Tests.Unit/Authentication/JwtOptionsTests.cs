using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using QuotesApi.Options;

namespace Quotes.Tests.Unit.Authentication;

public class JwtOptionsTests
{
    // 32 zero bytes, Base64-encoded: the smallest key HMAC-SHA256 accepts.
    private static readonly string ValidKey = Convert.ToBase64String(new byte[32]);

    // Mirrors Program.cs so binding and validation are tested the way the app uses them.
    private static JwtOptions Resolve(
        string? signingKey = null,
        string? issuer = "QuotesApi",
        string? audience = "QuotesApiClient",
        string? accessTokenLifetime = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["Jwt:SigningKey"] = signingKey ?? ValidKey,
            ["Jwt:Issuer"] = issuer,
            ["Jwt:Audience"] = audience,
            ["Jwt:AccessTokenLifetime"] = accessTokenLifetime,
        };

        // Drop nulls: a null key binds as default(TimeSpan) and skips the 15-minute default.
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(values.Where(v => v.Value is not null))
            .Build();

        var services = new ServiceCollection();
        services
            .AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName));
        services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();

        return services.BuildServiceProvider()
            .GetRequiredService<IOptions<JwtOptions>>()
            .Value;
    }

    [Fact]
    public void Bind_WhenSettingsAreValid_ReturnsKeyIssuerAudienceAndLifetime()
    {
        var options = Resolve(accessTokenLifetime: "00:30:00");

        options.SigningKeyBytes.Should().HaveCount(32);
        options.Issuer.Should().Be("QuotesApi");
        options.Audience.Should().Be("QuotesApiClient");
        options.AccessTokenLifetime.Should().Be(TimeSpan.FromMinutes(30));
    }

    [Fact]
    public void Bind_WhenLifetimeIsNotSet_DefaultsToFifteenMinutes()
    {
        var options = Resolve();

        options.AccessTokenLifetime.Should().Be(TimeSpan.FromMinutes(15));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_WhenSigningKeyIsEmpty_FailsAsMissing(string signingKey)
    {
        var act = () => Resolve(signingKey: signingKey);

        act.Should().Throw<OptionsValidationException>()
            .WithMessage("*Jwt:SigningKey is missing.*");
    }

    [Fact]
    public void Validate_WhenSigningKeyIsNotBase64_FailsWithClearError()
    {
        var act = () => Resolve(signingKey: "not-base64!");

        act.Should().Throw<OptionsValidationException>()
            .WithMessage("*Jwt:SigningKey must be a Base64 string.*");
    }

    [Fact]
    public void Validate_WhenSigningKeyIsShorterThan256Bits_Fails()
    {
        var weakKey = Convert.ToBase64String(new byte[31]);

        var act = () => Resolve(signingKey: weakKey);

        act.Should().Throw<OptionsValidationException>()
            .WithMessage("*Jwt:SigningKey must contain at least 256 bits.*");
    }

    [Fact]
    public void Validate_WhenIssuerIsMissing_Fails()
    {
        var act = () => Resolve(issuer: null);

        act.Should().Throw<OptionsValidationException>()
            .WithMessage("*Jwt:Issuer is missing.*");
    }

    [Fact]
    public void Validate_WhenAudienceIsBlank_Fails()
    {
        var act = () => Resolve(audience: " ");

        act.Should().Throw<OptionsValidationException>()
            .WithMessage("*Jwt:Audience is missing.*");
    }

    [Theory]
    [InlineData("00:00:00")]
    [InlineData("-00:05:00")]
    public void Validate_WhenLifetimeIsNotPositive_Fails(string lifetime)
    {
        var act = () => Resolve(accessTokenLifetime: lifetime);

        act.Should().Throw<OptionsValidationException>()
            .WithMessage("*Jwt:AccessTokenLifetime must be positive.*");
    }
}
