
namespace QuotesApi.Models;

public class RefreshToken
{
    public int Id { get; set; }

    // SHA256 hash; the raw refresh token is never stored.
    public string Token { get; set; } = string.Empty;

    public int UserId { get; set; }

    public User User { get; set; } = null!;

    public Guid FamilyId { get; set; }

    public DateTime ExpiresAt { get; set; }

    public DateTime? RevokedAt { get; set; }

    public string? ReplacedByToken { get; set; }
}
