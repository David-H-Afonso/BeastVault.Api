using BeastVault.Api.Contracts;
using BeastVault.Api.Domain.Entities;

namespace BeastVault.Api.Application.Interfaces;

public interface IAuthService
{
    /// <summary>Signs in with the username or the email.</summary>
    Task<LoginResponse?> LoginAsync(string usernameOrEmail, string? password, string? device);
    Task<User?> GetUserAsync(int userId);
    /// <summary>Changes the email, or removes it when empty. Returns the reason when it cannot be used.</summary>
    Task<string?> UpdateEmailAsync(int userId, string? email);
    Task<bool> IsSessionActiveAsync(string sessionId, int userId);
    Task<List<UserSessionDto>> GetSessionsAsync(int userId, string? currentSessionId);
    Task<bool> RevokeSessionAsync(int userId, string sessionId);
    Task RevokeOtherSessionsAsync(int userId, string? currentSessionId);
    Task<User?> CreateUserAsync(string username, string password, UserRole role = UserRole.Standard);
    Task<List<UserDto>> GetAllUsersAsync();
    Task<bool> DeleteUserAsync(int id);
    Task<bool> UpdatePasswordAsync(int userId, string? currentPassword, string newPassword, string? currentSessionId);
    Task<bool> AdminResetPasswordAsync(int userId, string newPassword);
    Task<bool> RenameUserAsync(int userId, string newUsername);
    Task<bool> UpdateRoleAsync(int requestingUserId, int targetUserId, UserRole newRole);
    Task<UserPreferencesDto> GetPreferencesAsync(int userId);
    Task<UserPreferencesDto> UpdatePreferencesAsync(int userId, UpdatePreferencesRequest request);
    string HashPassword(string password);
    bool VerifyPassword(string password, string hash);
}
