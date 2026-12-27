namespace BeastVault.Api.Domain.Entities;

public enum UserRole
{
    Standard = 0,
    Admin = 1
}

public class User
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    /// <summary>Optional second way to sign in, stored trimmed and in lower case.</summary>
    public string? Email { get; set; }
    public string? PasswordHash { get; set; }
    public UserRole Role { get; set; } = UserRole.Standard;
    public bool IsDefault { get; set; } = false;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<FileEntity> Files { get; set; } = [];
    public ICollection<PokemonEntity> Pokemon { get; set; } = [];
    public ICollection<TagEntity> Tags { get; set; } = [];
    public ICollection<PokemonBoxEntity> PokemonBoxes { get; set; } = [];
    public ICollection<DexHuntListEntity> DexHuntLists { get; set; } = [];
    public ICollection<SaveFileEntity> SaveFiles { get; set; } = [];
    public ICollection<UserTcgCardEntity> TcgCards { get; set; } = [];
    public ICollection<UserApiCredentialEntity> ApiCredentials { get; set; } = [];
    public ICollection<HouseholdConnection> HouseholdConnections { get; set; } = [];
    public UserPreference? Preferences { get; set; }
}
