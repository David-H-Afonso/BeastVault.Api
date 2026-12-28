using System.Security.Claims;
using BeastVault.Api.Contracts;
using BeastVault.Api.Domain.Entities;
using BeastVault.Api.Helpers;
using BeastVault.Api.Application.Interfaces;
using BeastVault.Api.Application.Services;

namespace BeastVault.Api.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this WebApplication app)
    {
        var anon = app.MapGroup("/auth").WithTags("Auth").AllowAnonymous();

        anon.MapPost("/login", async (LoginRequest request, HttpContext ctx, IAuthService authService, LoginThrottle throttle) =>
        {
            if (string.IsNullOrWhiteSpace(request.Username)) return Results.Unauthorized();
            if (!throttle.TryEnter(request.Username))
                return Results.Json(new { message = "Too many attempts. Try again in a few minutes." }, statusCode: StatusCodes.Status429TooManyRequests);
            var result = await authService.LoginAsync(request.Username, request.Password, ctx.Request.Headers.UserAgent);
            return result == null ? Results.Unauthorized() : Results.Ok(result);
        }).WithName("Login").RequireRateLimiting("login");

        // Closed unless Auth:AllowRegistration is set: administrators create the accounts.
        anon.MapPost("/register", async (RegisterRequest request, HttpContext ctx, IAuthService authService, IConfiguration configuration) =>
        {
            if (!configuration.GetValue<bool>("Auth:AllowRegistration"))
                return Results.Json(new { message = "Accounts are created by an administrator" }, statusCode: StatusCodes.Status403Forbidden);
            if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrEmpty(request.Password))
                return Results.BadRequest(new { message = "Username and password are required" });

            var user = await authService.CreateUserAsync(request.Username, request.Password);
            if (user == null)
                return Results.Conflict(new { message = "Username already exists" });

            var loginResponse = await authService.LoginAsync(request.Username, request.Password, ctx.Request.Headers.UserAgent);
            return loginResponse == null
                ? Results.StatusCode(500)
                : Results.Ok(loginResponse);
        }).WithName("Register");

        var authed = app.MapGroup("/auth").WithTags("Auth").RequireAuthorization();

        authed.MapGet("/me", async (HttpContext ctx, IAuthService authService) =>
        {
            var userId = ctx.GetUserId();
            var user = userId == null ? null : await authService.GetUserAsync(userId.Value);
            return user == null
                ? Results.Unauthorized()
                : Results.Ok(new MeResponse(user.Id, user.Username, user.Role.ToString(), user.Email));
        }).WithName("Me");

        authed.MapPut("/email", async (UpdateEmailRequest request, HttpContext ctx, IAuthService authService) =>
        {
            var userId = ctx.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var error = await authService.UpdateEmailAsync(userId.Value, request.Email);
            return error == null ? Results.Ok(new { message = "Email updated" }) : Results.BadRequest(new { message = error });
        }).WithName("UpdateOwnEmail");

        authed.MapPost("/logout", async (HttpContext ctx, IAuthService authService) =>
        {
            if (ctx.GetUserId() is { } userId && ctx.GetSessionId() is { } sessionId)
                await authService.RevokeSessionAsync(userId, sessionId);
            return Results.NoContent();
        }).WithName("Logout");

        authed.MapGet("/sessions", async (HttpContext ctx, IAuthService authService) =>
            ctx.GetUserId() is { } userId
                ? Results.Ok(await authService.GetSessionsAsync(userId, ctx.GetSessionId()))
                : Results.Unauthorized()).WithName("GetSessions");

        authed.MapDelete("/sessions/{id}", async (string id, HttpContext ctx, IAuthService authService) =>
            ctx.GetUserId() is not { } userId ? Results.Unauthorized()
                : await authService.RevokeSessionAsync(userId, id) ? Results.NoContent() : Results.NotFound()).WithName("RevokeSession");

        authed.MapDelete("/sessions", async (HttpContext ctx, IAuthService authService) =>
        {
            if (ctx.GetUserId() is not { } userId) return Results.Unauthorized();
            await authService.RevokeOtherSessionsAsync(userId, ctx.GetSessionId());
            return Results.NoContent();
        }).WithName("RevokeOtherSessions");

        authed.MapPut("/password", async (UpdatePasswordRequest request, HttpContext ctx, IAuthService authService) =>
        {
            var userId = ctx.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var success = await authService.UpdatePasswordAsync(userId.Value, request.CurrentPassword, request.NewPassword, ctx.GetSessionId());
            return success ? Results.Ok(new { message = "Password updated" }) : Results.BadRequest(new { message = "Invalid current password" });
        }).WithName("UpdatePassword");

        // Rename own account
        authed.MapPut("/username", async (RenameUserRequest request, HttpContext ctx, IAuthService authService) =>
        {
            var userId = ctx.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var success = await authService.RenameUserAsync(userId.Value, request.NewUsername);
            return success
                ? Results.Ok(new { message = "Username updated" })
                : Results.BadRequest(new { message = "Username already taken or invalid" });
        }).WithName("UpdateOwnUsername");

        // User preferences
        authed.MapGet("/preferences", async (HttpContext ctx, IAuthService authService) =>
        {
            var userId = ctx.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var prefs = await authService.GetPreferencesAsync(userId.Value);
            return Results.Ok(prefs);
        }).WithName("GetPreferences");

        authed.MapPut("/preferences", async (UpdatePreferencesRequest request, HttpContext ctx, IAuthService authService) =>
        {
            var userId = ctx.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var prefs = await authService.UpdatePreferencesAsync(userId.Value, request);
            return Results.Ok(prefs);
        }).WithName("UpdatePreferences");

        var admin = app.MapGroup("/auth/admin").WithTags("Auth").RequireAuthorization("AdminPolicy");

        admin.MapGet("/users", async (IAuthService authService) =>
        {
            var users = await authService.GetAllUsersAsync();
            return Results.Ok(users);
        }).WithName("GetAllUsers");

        admin.MapPost("/users", async (RegisterRequest request, IAuthService authService) =>
        {
            if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrEmpty(request.Password))
                return Results.BadRequest(new { message = "Username and password are required" });
            var user = await authService.CreateUserAsync(request.Username, request.Password);
            return user == null
                ? Results.Conflict(new { message = "Username already exists" })
                : Results.Ok(new UserDto(user.Id, user.Username, user.Role.ToString(), user.IsDefault, user.CreatedAt, user.Email));
        }).WithName("AdminCreateUser");

        admin.MapPut("/users/{id:int}/email", async (int id, UpdateEmailRequest request, IAuthService authService) =>
        {
            var error = await authService.UpdateEmailAsync(id, request.Email);
            return error == null ? Results.Ok(new { message = "Email updated" }) : Results.BadRequest(new { message = error });
        }).WithName("AdminUpdateEmail");

        admin.MapDelete("/users/{id:int}", async (int id, IAuthService authService) =>
        {
            var success = await authService.DeleteUserAsync(id);
            return success ? Results.NoContent() : Results.NotFound();
        }).WithName("DeleteUser");

        admin.MapPut("/users/{id:int}/password", async (int id, AdminResetPasswordRequest request, IAuthService authService) =>
        {
            var success = await authService.AdminResetPasswordAsync(id, request.NewPassword);
            return success ? Results.Ok(new { message = "Password reset" }) : Results.NotFound();
        }).WithName("AdminResetPassword");

        // Admin rename any user
        admin.MapPut("/users/{id:int}/username", async (int id, RenameUserRequest request, IAuthService authService) =>
        {
            var success = await authService.RenameUserAsync(id, request.NewUsername);
            return success
                ? Results.Ok(new { message = "Username updated" })
                : Results.BadRequest(new { message = "Username already taken or invalid" });
        }).WithName("AdminRenameUser");

        // Admin toggle role
        admin.MapPut("/users/{id:int}/role", async (int id, UpdateRoleRequest request, HttpContext ctx, IAuthService authService) =>
        {
            var requestingUserId = ctx.GetUserId();
            if (requestingUserId == null) return Results.Unauthorized();

            if (!Enum.TryParse<UserRole>(request.Role, true, out var role))
                return Results.BadRequest(new { message = "Invalid role. Use 'Admin' or 'Standard'" });

            var success = await authService.UpdateRoleAsync(requestingUserId.Value, id, role);
            return success
                ? Results.Ok(new { message = "Role updated" })
                : Results.BadRequest(new { message = "Cannot remove last admin" });
        }).WithName("AdminUpdateRole");
    }
}
