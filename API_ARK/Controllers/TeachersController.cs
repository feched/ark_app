using System.Security.Claims;
using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_ARK.Controllers;

/// <summary>
/// Данные кабинета преподавателя. Список дисциплин и закреплённых групп
/// строится по фактическим урокам в расписании.
/// </summary>
[ApiController]
[Route("api/teacher")]
[Authorize(Roles = "Teacher,Methodologist,Admin")]
public class TeachersController : ControllerBase
{
    private readonly AppDbContext _db;

    public TeachersController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet("{id:int}/disciplines")]
    public async Task<IActionResult> GetDisciplines(int id)
    {
        var teacher = await _db.Users
            .AsNoTracking()
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Id == id);

        if (teacher is null)
            return NotFound(new { message = "Преподаватель не найден" });

        // Преподаватель может смотреть только собственные дисциплины.
        if (User.IsInRole("Teacher") && !User.IsInRole("Admin") && !User.IsInRole("Methodologist"))
        {
            var raw = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!int.TryParse(raw, out var currentId) || currentId != id)
                return Forbid();
        }

        var entries = await _db.ScheduleEntries
            .AsNoTracking()
            .Include(e => e.Discipline)
            .Include(e => e.Group)
            .Where(e => e.TeacherId == id)
            .ToListAsync();

        var disciplines = entries
            .Where(e => e.Discipline is not null)
            .GroupBy(e => e.DisciplineId)
            .Select(g => new TeacherDisciplineDto
            {
                DisciplineId = g.Key,
                Discipline = g.First().Discipline?.NameDiscipline ?? string.Empty,
                Groups = g
                    .Select(e => e.Group?.NumberGroup ?? string.Empty)
                    .Where(number => !string.IsNullOrWhiteSpace(number))
                    .Distinct()
                    .OrderBy(number => number)
                    .ToList()
            })
            .Where(d => !string.IsNullOrWhiteSpace(d.Discipline))
            .OrderBy(d => d.Discipline)
            .ToList();

        return Ok(new TeacherDisciplinesDto
        {
            TeacherId = teacher.Id,
            TeacherName = FormatFullName(teacher),
            Disciplines = disciplines
        });
    }

    internal static string FormatFullName(User user)
    {
        // Сначала фамилия, затем имя и отчество.
        var parts = new[] { user.LastName, user.FirstName, user.Patronymic }
            .Where(part => !string.IsNullOrWhiteSpace(part));
        return string.Join(" ", parts);
    }

    public sealed class TeacherDisciplinesDto
    {
        public int TeacherId { get; set; }
        public string TeacherName { get; set; } = string.Empty;
        public List<TeacherDisciplineDto> Disciplines { get; set; } = new();
    }

    public sealed class TeacherDisciplineDto
    {
        public int DisciplineId { get; set; }
        public string Discipline { get; set; } = string.Empty;
        public List<string> Groups { get; set; } = new();
    }
}
