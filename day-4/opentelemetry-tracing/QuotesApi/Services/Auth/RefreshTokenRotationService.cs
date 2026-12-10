using QuotesApi.Models;

namespace QuotesApi.Services.Auth;

public enum RefreshTokenState
{
    Active,
    Reused,
    Expired,
    Revoked
}

/// <summary>
/// The refresh-token rotation rules, kept free of database access so they
/// can be unit-tested. AuthService loads and saves the tokens; this class
/// decides what happens to them.
/// </summary>
public class RefreshTokenRotationService
{
    public static readonly TimeSpan TokenLifetime = TimeSpan.FromDays(7);

    private readonly IClock _clock;

    public RefreshTokenRotationService(IClock clock)
    {
        _clock = clock;
    }

    public RefreshTokenState Evaluate(RefreshToken token)
    {
        // A token that was already replaced is being presented again:
        // someone is replaying an old token.
        if (token.ReplacedByToken is not null)
            return RefreshTokenState.Reused;

        if (token.ExpiresAt <= _clock.UtcNow)
            return RefreshTokenState.Expired;

        if (token.RevokedAt is not null)
            return RefreshTokenState.Revoked;

        return RefreshTokenState.Active;
    }

    /// <summary>
    /// Revokes every token in the rotation chain. Tokens already revoked
    /// keep their original revocation time.
    /// </summary>
    public void RevokeFamily(IEnumerable<RefreshToken> familyTokens)
    {
        var now = _clock.UtcNow;

        foreach (var token in familyTokens)
        {
            token.RevokedAt ??= now;
        }
    }

    /// <summary>
    /// Revokes the current token, links it to its replacement and
    /// returns the replacement in the same family.
    /// </summary>
    public RefreshToken Rotate(RefreshToken current, string newTokenHash)
    {
        var now = _clock.UtcNow;

        current.RevokedAt = now;
        current.ReplacedByToken = newTokenHash;

        return new RefreshToken
        {
            Token = newTokenHash,
            UserId = current.UserId,
            FamilyId = current.FamilyId,
            ExpiresAt = now.Add(TokenLifetime)
        };
    }
}
