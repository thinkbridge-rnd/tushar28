using QuotesApi.Models;

namespace QuotesApi.Services.Auth;

public enum RefreshTokenState
{
    Active,
    Reused,
    Expired,
    Revoked
}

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
        // Checked first: a replaced token being presented again is a replay.
        if (token.ReplacedByToken is not null)
            return RefreshTokenState.Reused;

        if (token.ExpiresAt <= _clock.UtcNow)
            return RefreshTokenState.Expired;

        if (token.RevokedAt is not null)
            return RefreshTokenState.Revoked;

        return RefreshTokenState.Active;
    }

    public void RevokeFamily(IEnumerable<RefreshToken> familyTokens)
    {
        var now = _clock.UtcNow;

        foreach (var token in familyTokens)
        {
            token.RevokedAt ??= now;
        }
    }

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
