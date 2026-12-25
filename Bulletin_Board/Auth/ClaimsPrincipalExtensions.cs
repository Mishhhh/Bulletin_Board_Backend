using System.Globalization;
using System.Security.Claims;

namespace Bulletin_Board.Auth
{
    public static class ClaimsPrincipalExtensions
    {
        public static int GetUserId(this ClaimsPrincipal principal)
        {
            if (TryGetUserId(principal, out int userId))
            {
                return userId;
            }

            throw new UnauthorizedAccessException("Authenticated user ID claim is missing or invalid.");
        }

        public static bool TryGetUserId(this ClaimsPrincipal principal, out int userId)
        {
            userId = 0;
            if (principal is null)
            {
                return false;
            }

            string? rawId = principal.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? principal.FindFirstValue("sub");

            return int.TryParse(rawId, NumberStyles.None, CultureInfo.InvariantCulture, out userId) && userId > 0;
        }

        public static bool IsAdmin(this ClaimsPrincipal principal)
        {
            return principal?.IsInRole("Admin") == true;
        }
    }
}
