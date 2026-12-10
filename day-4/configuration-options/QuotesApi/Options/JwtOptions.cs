namespace QuotesApi.Options;

/// <summary>
/// Typed settings for the API's own (custom) JWTs, bound from the "Jwt"
/// configuration section. The signing key is a secret: it comes from
/// user-secrets locally and from an environment variable (a Key Vault
/// reference) in production, never from appsettings.json.
/// Checked by <see cref="JwtOptionsValidator"/> when the app starts.
/// </summary>
public sealed record JwtOptions
{
    public const string SectionName = "Jwt";

    /// <summary>Base64-encoded HMAC-SHA256 key, at least 256 bits.</summary>
    public string SigningKey { get; init; } = string.Empty;

    public string Issuer { get; init; } = string.Empty;

    public string Audience { get; init; } = string.Empty;

    public TimeSpan AccessTokenLifetime { get; init; } = TimeSpan.FromMinutes(15);

    public byte[] SigningKeyBytes => Convert.FromBase64String(SigningKey);
}
