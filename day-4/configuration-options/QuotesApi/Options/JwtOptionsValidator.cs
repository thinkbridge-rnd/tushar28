using Microsoft.Extensions.Options;

namespace QuotesApi.Options;

/// <summary>
/// Rejects a missing or weak JWT configuration. Registered with
/// ValidateOnStart, so the app refuses to start instead of failing on the
/// first login.
/// </summary>
public sealed class JwtOptionsValidator : IValidateOptions<JwtOptions>
{
    /// <summary>HMAC-SHA256 needs a key of at least 256 bits.</summary>
    public const int MinimumKeyBytes = 32;

    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.SigningKey))
        {
            failures.Add("Jwt:SigningKey is missing.");
        }
        else
        {
            try
            {
                if (options.SigningKeyBytes.Length < MinimumKeyBytes)
                {
                    failures.Add("Jwt:SigningKey must contain at least 256 bits.");
                }
            }
            catch (FormatException)
            {
                failures.Add("Jwt:SigningKey must be a Base64 string.");
            }
        }

        if (string.IsNullOrWhiteSpace(options.Issuer))
        {
            failures.Add("Jwt:Issuer is missing.");
        }

        if (string.IsNullOrWhiteSpace(options.Audience))
        {
            failures.Add("Jwt:Audience is missing.");
        }

        if (options.AccessTokenLifetime <= TimeSpan.Zero)
        {
            failures.Add("Jwt:AccessTokenLifetime must be positive.");
        }

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }
}
