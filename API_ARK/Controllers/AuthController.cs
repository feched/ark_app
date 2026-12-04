using API_ARK.DTOs;
using API_ARK.Services;
using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_ARK.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly TokenService _tokens;

    public AuthController(AppDbContext db, TokenService tokens)
    {
        _db = db;
        _tokens = tokens;
    }

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Login) || string.IsNullOrWhiteSpace(request.Password))
            return BadRequest(new { message = "Введите логин и пароль" });

        var user = await _db.Users
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Login == request.Login);

        if (user?.Role == null ||
            string.IsNullOrEmpty(user.PasswordHash) ||
            !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
            return Unauthorized(new { message = "Неверный логин или пароль" });

        // Гигиена: удаляем просроченные и давно отозванные сессии этого пользователя.
        var now = _tokens.UtcNow;
        var staleSessions = await _db.UserSessions
            .Where(s => s.UserId == user.Id &&
                        (s.ExpiryDate <= now || (s.IsRevoked && s.CreatedAt < now.AddDays(-7))))
            .ToListAsync();
        _db.UserSessions.RemoveRange(staleSessions);

        var (session, refreshToken) = CreateSession(user.Id, request.RememberMe);
        _db.UserSessions.Add(session);
        await _db.SaveChangesAsync();

        return Ok(BuildResponse(user, session, refreshToken));
    }

    [AllowAnonymous]
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh([FromBody] RefreshRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            return BadRequest(new { message = "Refresh-токен не передан" });

        var hash = TokenService.HashRefreshToken(request.RefreshToken);
        var session = await _db.UserSessions
            .Include(s => s.User)
            .ThenInclude(u => u!.Role)
            .FirstOrDefaultAsync(s => s.TokenHash == hash);

        if (session?.User?.Role == null)
            return Unauthorized(new { message = "Сессия не найдена" });

        var user = session.User!;

        if (session.IsRevoked)
            return Unauthorized(new { message = "Сессия отозвана" });

        var now = _tokens.UtcNow;
        if (session.ExpiryDate <= now)
        {
            session.IsRevoked = true;
            session.RevokedAt = now;
            await _db.SaveChangesAsync();
            return Unauthorized(new { message = "Срок действия сессии истёк" });
        }

        // Rotation: старый refresh-токен отзывается, выдаётся пара новых токенов.
        var (newSession, newRefreshToken) = CreateSession(session.UserId, session.RememberMe);
        session.IsRevoked = true;
        session.RevokedAt = now;
        session.ReplacedByTokenHash = newSession.TokenHash;

        _db.UserSessions.Add(newSession);
        await _db.SaveChangesAsync();

        return Ok(BuildResponse(user, newSession, newRefreshToken));
    }

    [AllowAnonymous]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromBody] LogoutRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            return NoContent();

        var hash = TokenService.HashRefreshToken(request.RefreshToken);
        var session = await _db.UserSessions.FirstOrDefaultAsync(s => s.TokenHash == hash);

        if (session is { IsRevoked: false })
        {
            session.IsRevoked = true;
            session.RevokedAt = _tokens.UtcNow;
            await _db.SaveChangesAsync();
        }

        return NoContent();
    }

    private (UserSession Session, string RawToken) CreateSession(int userId, bool rememberMe)
    {
        var rawToken = TokenService.GenerateRefreshToken();

        var session = new UserSession
        {
            UserId = userId,
            TokenHash = TokenService.HashRefreshToken(rawToken),
            ExpiryDate = _tokens.GetRefreshExpiry(rememberMe),
            RememberMe = rememberMe,
            CreatedAt = _tokens.UtcNow
        };

        return (session, rawToken);
    }

    private LoginResponse BuildResponse(User user, UserSession session, string refreshToken)
    {
        var (accessToken, accessExpiresAt) =
            _tokens.CreateAccessToken(user.Id, user.Role!.NameRole);

        return new LoginResponse
        {
            AccessToken = accessToken,
            RefreshToken = refreshToken,
            Role = user.Role.NameRole,
            AccessTokenExpiresAt = accessExpiresAt,
            RefreshTokenExpiresAt = session.ExpiryDate
        };
    }
}
