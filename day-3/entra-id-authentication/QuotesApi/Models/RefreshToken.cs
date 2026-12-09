
namespace QuotesApi.Models;

public class RefreshToken
{
    public int Id { get; set; }

    // SHA256 hash of the actual refresh token
    public string Token { get; set; } = string.Empty;

    public int UserId { get; set; }

    public User User { get; set; } = null!;

    // Groups tokens belonging to the same rotation chain
    public Guid FamilyId { get; set; }

    public DateTime ExpiresAt { get; set; }

    public DateTime? RevokedAt { get; set; }

    // Hash of the replacement token
    public string? ReplacedByToken { get; set; }
}
