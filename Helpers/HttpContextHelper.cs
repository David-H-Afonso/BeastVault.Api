using System.Security.Claims;
using BeastVault.Api.Application.Services;

namespace BeastVault.Api.Helpers;

public static class HttpContextHelper
{
    public static int? GetUserId(this HttpContext context)
    {
        var claim = context.User.FindFirst(ClaimTypes.NameIdentifier);
        return claim != null && int.TryParse(claim.Value, out var id) ? id : null;
    }

    public static string? GetSessionId(this HttpContext context) =>
        context.User.FindFirst(AuthService.SessionClaim)?.Value;

    public static bool IsAdmin(this HttpContext context) =>
        context.User.IsInRole("Admin");

    public static bool IsHouseholdIntegration(this HttpContext context) =>
        context.User.Identities.Any(identity =>
            string.Equals(identity.AuthenticationType, "HouseholdIntegration", StringComparison.Ordinal));
}
