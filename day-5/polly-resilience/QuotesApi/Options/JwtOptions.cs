namespace QuotesApi.Options;

public sealed record JwtOptions
{
    public const string SectionName = "Jwt";

    /// <summary>Base64 HMAC-SHA256 key; a secret, so never in appsettings.json.</summary>
    public string SigningKey { get; init; } = string.Empty;

    public string Issuer { get; init; } = string.Empty;

    public string Audience { get; init; } = string.Empty;

    public TimeSpan AccessTokenLifetime { get; init; } = TimeSpan.FromMinutes(15);

    public byte[] SigningKeyBytes => Convert.FromBase64String(SigningKey);
}
