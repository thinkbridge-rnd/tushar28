namespace QuotesApi.Options;

/// <summary>
/// Validated settings for the API's own (custom) JWTs.
/// Built once at startup from the "Jwt" configuration section, so a missing
/// or weak signing key stops the app from starting instead of failing on the
/// first login. Shared by token validation (Program) and token issuing
/// (AuthService) so both always use the same key, issuer and audience.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    /// <summary>HMAC-SHA256 needs a key of at least 256 bits.</summary>
    public const int MinimumKeyBytes = 32;

    public const int DefaultExpiryMinutes = 15;

    private JwtOptions(byte[] signingKey, string issuer, string audience, int expiryMinutes)
    {
        SigningKey = signingKey;
        Issuer = issuer;
        Audience = audience;
        ExpiryMinutes = expiryMinutes;
    }

    public byte[] SigningKey { get; }

    public string Issuer { get; }

    public string Audience { get; }

    public int ExpiryMinutes { get; }

    public int ExpirySeconds => ExpiryMinutes * 60;

    public static JwtOptions FromConfiguration(IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);

        var secretKey = section["SecretKey"];
        if (string.IsNullOrWhiteSpace(secretKey))
        {
            throw new InvalidOperationException("Jwt:SecretKey is missing.");
        }

        byte[] signingKey;
        try
        {
            signingKey = Convert.FromBase64String(secretKey);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException("Jwt:SecretKey must be a Base64 string.");
        }

        if (signingKey.Length < MinimumKeyBytes)
        {
            throw new InvalidOperationException(
                "Jwt:SecretKey must contain at least 256 bits.");
        }

        var issuer = section["Issuer"];
        if (string.IsNullOrWhiteSpace(issuer))
        {
            throw new InvalidOperationException("Jwt:Issuer is missing.");
        }

        var audience = section["Audience"];
        if (string.IsNullOrWhiteSpace(audience))
        {
            throw new InvalidOperationException("Jwt:Audience is missing.");
        }

        var expiryMinutes = section.GetValue("ExpiryMinutes", DefaultExpiryMinutes);
        if (expiryMinutes <= 0)
        {
            throw new InvalidOperationException("Jwt:ExpiryMinutes must be positive.");
        }

        return new JwtOptions(signingKey, issuer, audience, expiryMinutes);
    }
}
