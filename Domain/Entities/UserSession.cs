namespace BeastVault.Api.Domain.Entities;

public class UserSession
{
    public string Id { get; set; } = string.Empty;
    public int UserId { get; set; }
    public string? Device { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime LastUsedAt { get; set; }
    public DateTime ExpiresAt { get; set; }

    public User User { get; set; } = null!;
}
