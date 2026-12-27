using System.IdentityModel.Tokens.Jwt;
using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using BeastVault.Api.Configuration;
using BeastVault.Api.Contracts;
using BeastVault.Api.Domain.Entities;
using BeastVault.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using BeastVault.Api.Application.Interfaces;

namespace BeastVault.Api.Application.Services;

public class AuthService : IAuthService
{
    public const string SessionClaim = "session_id";
    private static readonly TimeSpan LastUsedPrecision = TimeSpan.FromHours(1);

    private readonly AppDbContext _context;
    private readonly JwtSettings _jwtSettings;

    public AuthService(AppDbContext context, IOptions<JwtSettings> jwtSettings)
    {
        _context = context;
        _jwtSettings = jwtSettings.Value;
    }

    public async Task<LoginResponse?> LoginAsync(string usernameOrEmail, string? password, string? device)
    {
        var name = usernameOrEmail.Trim().ToLower();
        var user = await _context.Users
            .FirstOrDefaultAsync(u => u.Username.ToLower() == name || u.Email == name);

        if (user == null)
            return null;

        if (user.PasswordHash != null)
        {
            if (string.IsNullOrEmpty(password) || !VerifyPassword(password, user.PasswordHash))
                return null;
        }

        var now = DateTime.UtcNow;
        var session = new UserSession
        {
            Id = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
            UserId = user.Id,
            Device = string.IsNullOrWhiteSpace(device) ? null : device[..Math.Min(device.Length, 300)],
            CreatedAt = now,
            LastUsedAt = now,
            ExpiresAt = now.AddMinutes(_jwtSettings.AccessTokenMinutes)
        };
        _context.UserSessions.Add(session);
        await _context.SaveChangesAsync();
        await _context.UserSessions.Where(s => s.UserId == user.Id && s.ExpiresAt <= now).ExecuteDeleteAsync();

        var token = GenerateAccessToken(user, session);

        return new LoginResponse(
            UserId: user.Id,
            Username: user.Username,
            Role: user.Role.ToString(),
            Token: token);
    }

    public async Task<User?> CreateUserAsync(string username, string password, UserRole role = UserRole.Standard)
    {
        username = username.Trim();
        if (username.Length == 0 || string.IsNullOrEmpty(password) || await IsNameTakenAsync(username, null))
            return null;

        var user = new User
        {
            Username = username,
            PasswordHash = HashPassword(password),
            Role = role,
            CreatedAt = DateTime.UtcNow
        };

        _context.Users.Add(user);
        await _context.SaveChangesAsync();
        return user;
    }

    public async Task<List<UserDto>> GetAllUsersAsync() =>
        await _context.Users
            .OrderBy(u => u.CreatedAt)
            .Select(u => new UserDto(u.Id, u.Username, u.Role.ToString(), u.IsDefault, u.CreatedAt, u.Email))
            .ToListAsync();

    public async Task<bool> DeleteUserAsync(int id)
    {
        var user = await _context.Users.FindAsync(id);
        if (user == null || user.IsDefault)
            return false;

        _context.Users.Remove(user);
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<bool> UpdatePasswordAsync(int userId, string? currentPassword, string newPassword, string? currentSessionId)
    {
        if (string.IsNullOrEmpty(newPassword)) return false;

        var user = await _context.Users.FindAsync(userId);
        if (user == null) return false;

        if (user.PasswordHash != null
            && (string.IsNullOrEmpty(currentPassword) || !VerifyPassword(currentPassword, user.PasswordHash)))
            return false;

        user.PasswordHash = HashPassword(newPassword);
        await _context.SaveChangesAsync();
        await RevokeOtherSessionsAsync(userId, currentSessionId);
        return true;
    }

    public async Task<bool> AdminResetPasswordAsync(int userId, string newPassword)
    {
        if (string.IsNullOrEmpty(newPassword)) return false;

        var user = await _context.Users.FindAsync(userId);
        if (user == null) return false;

        user.PasswordHash = HashPassword(newPassword);
        await _context.SaveChangesAsync();
        await RevokeOtherSessionsAsync(userId, null);
        return true;
    }

    public async Task<User?> GetUserAsync(int userId) =>
        await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);

    public async Task<string?> UpdateEmailAsync(int userId, string? email)
    {
        var user = await _context.Users.FindAsync(userId);
        if (user == null) return "User not found";

        email = email?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(email)) email = null;
        else if (email.Length > 254 || !MailAddress.TryCreate(email, out var parsed) || parsed.Address != email)
            return "Invalid email";
        else if (await IsNameTakenAsync(email, userId))
            return "Email already in use";

        user.Email = email;
        await _context.SaveChangesAsync();
        return null;
    }

    // Usernames and emails share one namespace, so whatever is typed at sign-in means a single account.
    private Task<bool> IsNameTakenAsync(string name, int? exceptUserId)
    {
        name = name.ToLower();
        return _context.Users.AnyAsync(u => u.Id != exceptUserId && (u.Username.ToLower() == name || u.Email == name));
    }

    public async Task<bool> IsSessionActiveAsync(string sessionId, int userId)
    {
        var now = DateTime.UtcNow;
        var session = await _context.UserSessions.AsNoTracking()
            .Where(s => s.Id == sessionId && s.UserId == userId && s.ExpiresAt > now)
            .Select(s => new { s.LastUsedAt })
            .FirstOrDefaultAsync();
        if (session is null) return false;

        if (now - session.LastUsedAt > LastUsedPrecision)
        {
            await _context.UserSessions.Where(s => s.Id == sessionId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.LastUsedAt, now));
        }
        return true;
    }

    public Task<List<UserSessionDto>> GetSessionsAsync(int userId, string? currentSessionId)
    {
        var now = DateTime.UtcNow;
        return _context.UserSessions.AsNoTracking()
            .Where(s => s.UserId == userId && s.ExpiresAt > now)
            .OrderByDescending(s => s.LastUsedAt)
            .Select(s => new UserSessionDto(s.Id, s.Device,
                DateTime.SpecifyKind(s.CreatedAt, DateTimeKind.Utc),
                DateTime.SpecifyKind(s.LastUsedAt, DateTimeKind.Utc),
                s.Id == currentSessionId))
            .ToListAsync();
    }

    public async Task<bool> RevokeSessionAsync(int userId, string sessionId) =>
        await _context.UserSessions.Where(s => s.UserId == userId && s.Id == sessionId).ExecuteDeleteAsync() > 0;

    public Task RevokeOtherSessionsAsync(int userId, string? currentSessionId) =>
        _context.UserSessions.Where(s => s.UserId == userId && s.Id != currentSessionId).ExecuteDeleteAsync();

    public async Task<bool> RenameUserAsync(int userId, string newUsername)
    {
        if (string.IsNullOrWhiteSpace(newUsername)) return false;

        var user = await _context.Users.FindAsync(userId);
        if (user == null) return false;

        newUsername = newUsername.Trim();
        if (await IsNameTakenAsync(newUsername, userId))
            return false;

        user.Username = newUsername;
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<bool> UpdateRoleAsync(int requestingUserId, int targetUserId, UserRole newRole)
    {
        var target = await _context.Users.FindAsync(targetUserId);
        if (target == null) return false;

        // If demoting from admin, ensure at least 1 admin remains
        if (target.Role == UserRole.Admin && newRole != UserRole.Admin)
        {
            var adminCount = await _context.Users.CountAsync(u => u.Role == UserRole.Admin);
            if (adminCount <= 1) return false;
        }

        target.Role = newRole;
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<UserPreferencesDto> GetPreferencesAsync(int userId)
    {
        var prefs = await _context.UserPreferences.FindAsync(userId);
        if (prefs == null)
        {
            return new UserPreferencesDto("dark", "browse", "sprites", "diagonal-45", "list", "expanded", "move");
        }
        return new UserPreferencesDto(prefs.Theme, prefs.ViewMode, prefs.SpriteType, prefs.BackgroundType, prefs.BrowseLayout, prefs.OrganizeDensity, prefs.KanbanDragMode);
    }

    public async Task<UserPreferencesDto> UpdatePreferencesAsync(int userId, UpdatePreferencesRequest request)
    {
        var prefs = await _context.UserPreferences.FindAsync(userId);
        if (prefs == null)
        {
            prefs = new UserPreference { UserId = userId };
            _context.UserPreferences.Add(prefs);
        }

        if (request.Theme != null) prefs.Theme = request.Theme;
        if (request.ViewMode != null) prefs.ViewMode = request.ViewMode;
        if (request.SpriteType != null) prefs.SpriteType = request.SpriteType;
        if (request.BackgroundType != null) prefs.BackgroundType = request.BackgroundType;
        if (request.BrowseLayout != null) prefs.BrowseLayout = request.BrowseLayout;
        if (request.OrganizeDensity != null) prefs.OrganizeDensity = request.OrganizeDensity;
        if (request.KanbanDragMode != null) prefs.KanbanDragMode = request.KanbanDragMode;

        await _context.SaveChangesAsync();
        return new UserPreferencesDto(prefs.Theme, prefs.ViewMode, prefs.SpriteType, prefs.BackgroundType, prefs.BrowseLayout, prefs.OrganizeDensity, prefs.KanbanDragMode);
    }

    public string HashPassword(string password) =>
        BCrypt.Net.BCrypt.HashPassword(password, workFactor: 12);

    public bool VerifyPassword(string password, string hash) =>
        BCrypt.Net.BCrypt.Verify(password, hash);

    private string GenerateAccessToken(User user, UserSession session)
    {
        var tokenHandler = new JwtSecurityTokenHandler();
        var key = Encoding.UTF8.GetBytes(_jwtSettings.SecretKey);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Username),
            new(ClaimTypes.Role, user.Role.ToString()),
            new(SessionClaim, session.Id)
        };

        var tokenDescriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Expires = session.ExpiresAt,
            Issuer = _jwtSettings.Issuer,
            Audience = _jwtSettings.Audience,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(key),
                SecurityAlgorithms.HmacSha256Signature)
        };

        var token = tokenHandler.CreateToken(tokenDescriptor);
        return tokenHandler.WriteToken(token);
    }
}
