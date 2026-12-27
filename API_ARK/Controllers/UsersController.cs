using System.Security.Claims;
using API_ARK.DTOs;
using API_ARK.Services;
using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_ARK.Controllers;

/// <summary>
/// Управление учётными записями. Доступно только администратору.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin")]
public class UsersController : ControllerBase
{
    private readonly AppDbContext _db;

    public UsersController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<IActionResult> GetUsers()
    {
        var users = await _db.Users
            .AsNoTracking()
            .Include(u => u.Role)
            .OrderBy(u => u.LastName)
            .ThenBy(u => u.FirstName)
            .ToListAsync();

        return Ok(users.Select(MapUser));
    }

    [HttpGet("roles")]
    public async Task<IActionResult> GetRoles() =>
        Ok(await _db.Roles
            .AsNoTracking()
            .OrderBy(r => r.Id)
            .Select(r => new RoleDto
            {
                Id = r.Id,
                NameRole = r.NameRole,
                Alias = r.Alias,
                Description = r.Description
            })
            .ToListAsync());

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetUser(int id)
    {
        var user = await _db.Users
            .AsNoTracking()
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Id == id);

        return user is null
            ? NotFound(new { message = "Пользователь не найден" })
            : Ok(MapUser(user));
    }

    [HttpGet("{id:int}/dependencies")]
    public async Task<IActionResult> GetDependencies(int id)
    {
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
        if (user is null)
            return NotFound(new { message = "Пользователь не найден" });

        return Ok(await CountDependenciesAsync(id));
    }

    [HttpPost]
    public async Task<IActionResult> CreateUser([FromBody] CreateUserRequest request)
    {
        var error = await ValidateAsync(request.Login, request.RoleId, request.LastName, request.FirstName, null);
        if (error is not null)
            return BadRequest(new { message = error });

        if (string.IsNullOrWhiteSpace(request.Password))
            return BadRequest(new { message = "Пароль обязателен" });

        var login = request.Login.Trim();
        if (await LoginExistsAsync(login, null))
            return BadRequest(new { message = "Пользователь с таким логином уже существует" });

        var user = new User
        {
            Login = login,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            LastName = request.LastName.Trim(),
            FirstName = request.FirstName.Trim(),
            Patronymic = Normalize(request.Patronymic),
            Email = Normalize(request.Email),
            RoleId = request.RoleId,
            CreatedAt = DateTime.UtcNow
        };

        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        user.Role = await _db.Roles.AsNoTracking().FirstAsync(r => r.Id == user.RoleId);
        return StatusCode(StatusCodes.Status201Created, MapUser(user));
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> UpdateUser(int id, [FromBody] UpdateUserRequest request)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id);
        if (user is null)
            return NotFound(new { message = "Пользователь не найден" });

        var error = await ValidateAsync(request.Login, request.RoleId, request.LastName, request.FirstName, id);
        if (error is not null)
            return BadRequest(new { message = error });

        var login = request.Login.Trim();
        if (await LoginExistsAsync(login, id))
            return BadRequest(new { message = "Пользователь с таким логином уже существует" });

        user.Login = login;
        user.LastName = request.LastName.Trim();
        user.FirstName = request.FirstName.Trim();
        user.Patronymic = Normalize(request.Patronymic);
        user.Email = Normalize(request.Email);
        user.RoleId = request.RoleId;

        if (!string.IsNullOrWhiteSpace(request.Password))
            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password);

        await _db.SaveChangesAsync();

        user.Role = await _db.Roles.AsNoTracking().FirstAsync(r => r.Id == user.RoleId);
        return Ok(MapUser(user));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteUser(int id, [FromQuery] bool cascade = false)
    {
        var user = await _db.Users
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Id == id);
        if (user is null)
            return NotFound(new { message = "Пользователь не найден" });

        // Администратора и собственную учётную запись удалять нельзя:
        // это защищает систему от потери единственного управляющего.
        var isAdmin = string.Equals(user.Role?.NameRole, "Admin", StringComparison.OrdinalIgnoreCase);
        var currentUserId = GetCurrentUserId();
        if (isAdmin || (currentUserId.HasValue && currentUserId.Value == id))
            return BadRequest(new { message = "Вы не можете удалить администратора" });

        var dependencies = await CountDependenciesAsync(id);
        if (dependencies.Count > 0 && !cascade)
            return Conflict(dependencies);

        var sessions = await _db.UserSessions.Where(s => s.UserId == id).ToListAsync();
        _db.UserSessions.RemoveRange(sessions);

        var teacherEntries = await _db.ScheduleEntries.Where(e => e.TeacherId == id).ToListAsync();
        _db.ScheduleEntries.RemoveRange(teacherEntries);

        _db.Users.Remove(user);
        await _db.SaveChangesAsync();

        return NoContent();
    }

    private int? GetCurrentUserId()
    {
        var raw = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return int.TryParse(raw, out var id) ? id : null;
    }

    private async Task<DependencyInfoDto> CountDependenciesAsync(int userId)
    {
        var sessions = await _db.UserSessions.CountAsync(s => s.UserId == userId);
        var lessons = await _db.ScheduleEntries.CountAsync(e => e.TeacherId == userId);

        return DependencyHelper.Build(
            ("сессий", sessions),
            ("уроков в расписании", lessons));
    }

    private async Task<string?> ValidateAsync(
        string login,
        int roleId,
        string lastName,
        string firstName,
        int? excludedUserId)
    {
        if (string.IsNullOrWhiteSpace(login))
            return "Логин обязателен";
        if (string.IsNullOrWhiteSpace(lastName))
            return "Фамилия обязательна";
        if (string.IsNullOrWhiteSpace(firstName))
            return "Имя обязательно";
        if (!await _db.Roles.AnyAsync(r => r.Id == roleId))
            return "Роль не найдена";

        _ = excludedUserId; // зарезервировано для будущих проверок
        return null;
    }

    private Task<bool> LoginExistsAsync(string login, int? excludedUserId)
    {
        var normalized = login.ToLower();
        return _db.Users.AnyAsync(u =>
            u.Login.ToLower() == normalized &&
            (!excludedUserId.HasValue || u.Id != excludedUserId.Value));
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static UserDto MapUser(User user) => new()
    {
        Id = user.Id,
        Login = user.Login,
        LastName = user.LastName,
        FirstName = user.FirstName,
        Patronymic = user.Patronymic,
        Email = user.Email,
        RoleId = user.RoleId,
        Role = user.Role?.NameRole ?? string.Empty,
        RoleAlias = string.IsNullOrWhiteSpace(user.Role?.Alias)
            ? user.Role?.NameRole ?? string.Empty
            : user.Role!.Alias!,
        CreatedAt = user.CreatedAt
    };
}
