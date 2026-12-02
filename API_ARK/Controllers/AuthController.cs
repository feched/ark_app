using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using API_ARK.DTOs;
using ARK_Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace API_ARK.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;

    public AuthController(AppDbContext db, IConfiguration config)
    {
        _db = db;
        _config = config;
    }

    // ВРЕМЕННЫЙ МЕТОД ДЛЯ СОЗДАНИЯ ТЕСТОВОГО ПОЛЬЗОВАТЕЛЯ
    [HttpPost("register-test")]
    public async Task<IActionResult> RegisterTest([FromBody] LoginRequest request)
    {
        if (await _db.Users.AnyAsync(u => u.Login == request.Login))
            return BadRequest("Пользователь уже существует");

        // Создаем роль, если ее нет
        var role = await _db.Roles.FirstOrDefaultAsync(r => r.NameRole == "Methodologist");
        if (role == null)
        {
            role = new ARK_Domain.Entities.Role { NameRole = "Methodologist" };
            _db.Roles.Add(role);
            await _db.SaveChangesAsync();
        }

        var user = new ARK_Domain.Entities.User
        {
            Login = request.Login,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            LastName = "Тестов",
            FirstName = "Тест",
            RoleId = role.Id
        };

        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        return Ok("Пользователь успешно создан");
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        var user = await _db.Users
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Login == request.Login);

        if (user == null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
            return Unauthorized(new { message = "Неверный логин или пароль" });

        var token = GenerateJwtToken(user.Id, user.Role!.NameRole);

        return Ok(new LoginResponse
        {
            AccessToken = token,
            Role = user.Role.NameRole
        });
    }

    private string GenerateJwtToken(int userId, string role)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Role, role)
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_config["Jwt:Key"]!));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _config["Jwt:Issuer"],
            audience: _config["Jwt:Audience"],
            claims: claims,
            expires: DateTime.UtcNow.AddHours(8),
            signingCredentials: creds
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}