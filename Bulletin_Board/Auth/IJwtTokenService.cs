using System.Security.Claims;

namespace Bulletin_Board.Auth
{
    public sealed record TokenResult(string Token, DateTime ExpiresAtUtc);

    public interface IJwtTokenService
    {
        TokenResult CreateToken(int userId, string name, string email, string role = "Member");
        ClaimsPrincipal? ValidateToken(string token);
    }
}
