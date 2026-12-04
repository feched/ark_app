using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace API_ARK.Services;

/// <summary>
/// Выпуск access- и refresh-токенов. Refresh-токен существует только у клиента,
/// в базе хранится его SHA-256 хэш.
/// </summary>
public sealed class TokenService
{
    private readonly IConfiguration _config;
    private readonly TimeProvider _clock;

    public TokenService(IConfiguration config, TimeProvider clock)
    {
        _config = config;
        _clock = clock;
    }

    public int AccessTokenMinutes => _config.GetValue("Jwt:AccessTokenMinutes", 15);
    public int RememberMeDays => _config.GetValue("Auth:RememberMeDays", 30);
    public int SessionHours => _config.GetValue("Auth:SessionHours", 8);

    public DateTime UtcNow => _clock.GetUtcNow().UtcDateTime;

    public (string Token, DateTime ExpiresAt) CreateAccessToken(int userId, string role)
    {
        var key = _config["Jwt:Key"]
                  ?? throw new InvalidOperationException("Не задан Jwt:Key");

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Role, role)
        };

        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
            SecurityAlgorithms.HmacSha256);

        var expiresAt = UtcNow.AddMinutes(AccessTokenMinutes);
        var token = new JwtSecurityToken(
            issuer: _config["Jwt:Issuer"],
            audience: _config["Jwt:Audience"],
            claims: claims,
            notBefore: UtcNow,
            expires: expiresAt,
            signingCredentials: credentials);

        return (new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
    }

    public DateTime GetRefreshExpiry(bool rememberMe) =>
        rememberMe ? UtcNow.AddDays(RememberMeDays) : UtcNow.AddHours(SessionHours);

    public static string GenerateRefreshToken() =>
        Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(64));

    public static string HashRefreshToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
}
