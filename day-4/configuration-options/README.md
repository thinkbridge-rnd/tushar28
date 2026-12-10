# Day 4 — Configuration done right

QuotesApi reads its JWT settings through the IOptions pattern: a typed
`JwtOptions` record, bound from the `Jwt` section and checked when the app
starts.

## JwtOptions class

`QuotesApi/Options/JwtOptions.cs`

```csharp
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
```

`QuotesApi/Options/JwtOptionsValidator.cs` rejects a missing, non-Base64 or
too-short key (under 256 bits), a blank issuer or audience, and a lifetime that
is zero or negative.

## appsettings section

`QuotesApi/appsettings.json`

```json
"Jwt":
{
    "Issuer": "QuotesApi",
    "Audience": "QuotesApiClient",
    "AccessTokenLifetime": "00:15:00"
}
```

`SigningKey` is a secret, so it is not in any appsettings file:

- **Local dev:** `dotnet user-secrets set Jwt:SigningKey "<base64 key>"`
- **Production:** the environment variable `Jwt__SigningKey` holds a Key Vault
  reference: `@Microsoft.KeyVault(SecretUri=https://<vault>.vault.azure.net/secrets/JwtSigningKey/)`

Configuration is read in this order, and later sources win:
`appsettings.json`, then `appsettings.{Environment}.json`, then user-secrets
(Development only), then environment variables.

## DI registration

`QuotesApi/Program.cs`

```csharp
builder.Services
    .AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
    .ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();
```

`ValidateOnStart()` runs the validator when the app starts, so a bad config
stops startup instead of failing on the first login.

The JWT bearer handler gets the same options from DI:

```csharp
builder.Services
    .AddOptions<JwtBearerOptions>(CustomJwtScheme)
    .Configure<IOptions<JwtOptions>>((bearer, jwt) =>
    {
        var options = jwt.Value;

        bearer.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = options.Issuer,
            ValidAudience = options.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(options.SigningKeyBytes),
            // ...
        };
    });
```

## Injecting it in a service

`QuotesApi/Services/Auth/AuthService.cs`

```csharp
public AuthService(
    AppDbContext context,
    IOptions<JwtOptions> jwtOptions,
    /* ... */)
{
    _jwtOptions = jwtOptions.Value;
}

private string GenerateAccessToken(User user, DateTime now)
{
    var signingKey = new SymmetricSecurityKey(_jwtOptions.SigningKeyBytes);
    // ...
    var token = new JwtSecurityToken(
        issuer: _jwtOptions.Issuer,
        audience: _jwtOptions.Audience,
        claims: claims,
        notBefore: now,
        expires: now.Add(_jwtOptions.AccessTokenLifetime),
        signingCredentials: credentials);
    // ...
}
```

This uses `IOptions<T>`, not `IOptionsSnapshot<T>`. The bearer handler reads
the key, issuer and audience once at startup. If `AuthService` picked up a new
key mid-run, it would issue tokens the handler rejects. Use
`IOptionsSnapshot<T>` for scoped settings that can safely change per request,
and `IOptionsMonitor<T>` for singletons that need change notifications.
