using Azure.Core;

namespace QuotesProxy;

/// <summary>
/// Development only: a dev machine has no managed identity, so this returns the local
/// `dotnet user-jwts` token kept in user secrets. The deployed API rejects that token.
/// </summary>
public class DevTokenCredential(IConfiguration configuration) : TokenCredential
{
    public override AccessToken GetToken(TokenRequestContext context, CancellationToken cancellationToken) =>
        new(configuration["QuotesApi:DevToken"]
            ?? throw new InvalidOperationException("QuotesApi:DevToken is missing from user secrets. See README.md."),
            DateTimeOffset.UtcNow.AddHours(1));

    public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext context, CancellationToken cancellationToken) =>
        ValueTask.FromResult(GetToken(context, cancellationToken));
}
