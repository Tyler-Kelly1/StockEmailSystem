using System.Security.Claims;

namespace StockEmailSystem.UserConfig.Security;

internal static class ClaimsPrincipalExtensions
{
    public static bool TryGetUserUuid(this ClaimsPrincipal principal, out Guid userUuid)
    {
        var raw = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out userUuid);
    }
}
