using Microsoft.Extensions.Options;
using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Bulletin_Board.Auth
{
    public sealed class JwtTokenService : IJwtTokenService
    {
        private const int MinimumKeyBytes = 32;
        private readonly AuthOptions _options;
        private readonly byte[] _signingKeyBytes;

        public JwtTokenService(IOptions<AuthOptions> options)
        {
            _options = options?.Value ?? throw new ArgumentNullException(nameof(options));

            if (string.IsNullOrEmpty(_options.SigningKey))
            {
                throw new InvalidOperationException("Auth:SigningKey must be configured.");
            }

            _signingKeyBytes = Encoding.UTF8.GetBytes(_options.SigningKey);
            if (_signingKeyBytes.Length < MinimumKeyBytes)
            {
                throw new InvalidOperationException(
                    $"Auth:SigningKey must be at least {MinimumKeyBytes} UTF-8 bytes.");
            }

            if (_options.TokenLifetimeMinutes <= 0)
            {
                throw new InvalidOperationException("Auth:TokenLifetimeMinutes must be greater than zero.");
            }
        }

        public TokenResult CreateToken(int userId, string name, string email, string role = "Member")
        {
            if (userId <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(userId), "User ID must be positive.");
            }

            string normalizedRole = string.IsNullOrWhiteSpace(role) ? "Member" : role.Trim();
            DateTimeOffset now = DateTimeOffset.UtcNow;
            DateTimeOffset expiresAt = now.AddMinutes(_options.TokenLifetimeMinutes);

            var header = new Dictionary<string, object>
            {
                ["alg"] = "HS256",
                ["typ"] = "JWT"
            };

            var payload = new Dictionary<string, object>
            {
                ["sub"] = userId.ToString(CultureInfo.InvariantCulture),
                ["name"] = name ?? string.Empty,
                ["email"] = email ?? string.Empty,
                ["role"] = normalizedRole,
                ["iss"] = _options.Issuer,
                ["aud"] = _options.Audience,
                ["iat"] = now.ToUnixTimeSeconds(),
                ["exp"] = expiresAt.ToUnixTimeSeconds()
            };

            string headerEncoded = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(header));
            string payloadEncoded = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(payload));
            string unsignedToken = $"{headerEncoded}.{payloadEncoded}";
            byte[] signatureBytes = ComputeSignature(unsignedToken);
            string signatureEncoded = Base64UrlEncode(signatureBytes);

            return new TokenResult($"{unsignedToken}.{signatureEncoded}", expiresAt.UtcDateTime);
        }

        public ClaimsPrincipal? ValidateToken(string token)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                return null;
            }

            string[] parts = token.Split('.');
            if (parts.Length != 3 ||
                string.IsNullOrEmpty(parts[0]) ||
                string.IsNullOrEmpty(parts[1]) ||
                string.IsNullOrEmpty(parts[2]))
            {
                return null;
            }

            byte[] headerBytes;
            byte[] payloadBytes;
            byte[] actualSignature;
            try
            {
                headerBytes = Base64UrlDecode(parts[0]);
                payloadBytes = Base64UrlDecode(parts[1]);
                actualSignature = Base64UrlDecode(parts[2]);
            }
            catch (FormatException)
            {
                return null;
            }

            byte[] expectedSignature = ComputeSignature($"{parts[0]}.{parts[1]}");
            if (!CryptographicOperations.FixedTimeEquals(actualSignature, expectedSignature))
            {
                return null;
            }

            try
            {
                using JsonDocument headerDoc = JsonDocument.Parse(headerBytes);
                JsonElement headerRoot = headerDoc.RootElement;
                if (!headerRoot.TryGetProperty("alg", out JsonElement algProp) ||
                    !string.Equals(algProp.GetString(), "HS256", StringComparison.Ordinal))
                {
                    return null;
                }

                if (headerRoot.TryGetProperty("typ", out JsonElement typProp) &&
                    !string.Equals(typProp.GetString(), "JWT", StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                using JsonDocument payloadDoc = JsonDocument.Parse(payloadBytes);
                JsonElement root = payloadDoc.RootElement;

                if (!root.TryGetProperty("iss", out JsonElement issProp) ||
                    !string.Equals(issProp.GetString(), _options.Issuer, StringComparison.Ordinal))
                {
                    return null;
                }

                if (!root.TryGetProperty("aud", out JsonElement audProp) ||
                    !string.Equals(audProp.GetString(), _options.Audience, StringComparison.Ordinal))
                {
                    return null;
                }

                if (!root.TryGetProperty("exp", out JsonElement expProp) ||
                    !expProp.TryGetInt64(out long expUnix))
                {
                    return null;
                }

                long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                if (nowUnix >= expUnix)
                {
                    return null;
                }

                if (!root.TryGetProperty("sub", out JsonElement subProp))
                {
                    return null;
                }

                string? subValue = subProp.GetString();
                if (string.IsNullOrEmpty(subValue) ||
                    !int.TryParse(subValue, NumberStyles.None, CultureInfo.InvariantCulture, out int userId) ||
                    userId <= 0)
                {
                    return null;
                }

                string name = root.TryGetProperty("name", out JsonElement nameProp)
                    ? nameProp.GetString() ?? string.Empty
                    : string.Empty;

                string email = root.TryGetProperty("email", out JsonElement emailProp)
                    ? emailProp.GetString() ?? string.Empty
                    : string.Empty;

                string role = root.TryGetProperty("role", out JsonElement roleProp)
                    ? (string.IsNullOrWhiteSpace(roleProp.GetString()) ? "Member" : roleProp.GetString()!)
                    : "Member";

                var claims = new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, subValue),
                    new Claim(ClaimTypes.Name, name),
                    new Claim(ClaimTypes.Email, email),
                    new Claim(ClaimTypes.Role, role)
                };

                var identity = new ClaimsIdentity(claims, "Bearer");
                return new ClaimsPrincipal(identity);
            }
            catch (JsonException)
            {
                return null;
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }

        private byte[] ComputeSignature(string unsignedToken)
        {
            using var hmac = new HMACSHA256(_signingKeyBytes);
            return hmac.ComputeHash(Encoding.ASCII.GetBytes(unsignedToken));
        }

        private static string Base64UrlEncode(byte[] bytes)
        {
            return Convert.ToBase64String(bytes)
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
        }

        private static byte[] Base64UrlDecode(string input)
        {
            string padded = input.Replace('-', '+').Replace('_', '/');
            int remainder = padded.Length % 4;
            if (remainder == 2)
            {
                padded += "==";
            }
            else if (remainder == 3)
            {
                padded += "=";
            }
            else if (remainder == 1)
            {
                throw new FormatException("Invalid Base64Url length.");
            }

            return Convert.FromBase64String(padded);
        }
    }
}
