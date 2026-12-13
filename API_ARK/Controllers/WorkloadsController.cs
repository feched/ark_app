using API_ARK.DTOs;
using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_ARK.Controllers;

/// <summary>
/// Нагрузка преподавателей: какие дисциплины из учебных планов закреплены
/// за конкретными преподавателями. По этой связи редактор расписания
/// показывает только подходящих преподавателей.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Methodologist,Admin")]
public class WorkloadsController : ControllerBase
{
    private readonly AppDbContext _db;

    public WorkloadsController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] int? teacherId,
        [FromQuery] int? disciplineId,
        [FromQuery] int? curriculumId)
    {
        var query = _db.Workloads
            .AsNoTracking()
            .Include(w => w.Teacher)
            .Include(w => w.Discipline)
            .Include(w => w.Curriculum)
            .Include(w => w.Group)
            .AsQueryable();

        if (teacherId.HasValue)
            query = query.Where(w => w.TeacherId == teacherId.Value);
        if (disciplineId.HasValue)
            query = query.Where(w => w.DisciplineId == disciplineId.Value);
        if (curriculumId.HasValue)
            query = query.Where(w => w.CurriculumId == curriculumId.Value);

        var workloads = await query
            .OrderBy(w => w.Teacher!.LastName)
            .ThenBy(w => w.Discipline!.NameDiscipline)
            .ToListAsync();

        return Ok(workloads.Select(MapWorkload));
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] WorkloadRequest request)
    {
        if (request.TeacherId <= 0)
            return BadRequest(new { message = "Выберите преподавателя" });
        if (request.DisciplineId <= 0)
            return BadRequest(new { message = "Выберите дисциплину" });

        var teacher = await _db.Users
            .AsNoTracking()
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Id == request.TeacherId);
        if (teacher is null || teacher.Role?.NameRole != "Teacher")
            return BadRequest(new { message = "Преподаватель не найден" });

        if (!await _db.Disciplines.AsNoTracking().AnyAsync(d => d.Id == request.DisciplineId))
            return BadRequest(new { message = "Дисциплина не найдена" });

        if (request.CurriculumId.HasValue &&
            !await _db.Curricula.AsNoTracking().AnyAsync(c => c.Id == request.CurriculumId.Value))
            return BadRequest(new { message = "Учебный план не найден" });

        var duplicate = await _db.Workloads
            .AsNoTracking()
            .AnyAsync(w => w.TeacherId == request.TeacherId &&
                           w.DisciplineId == request.DisciplineId &&
                           w.CurriculumId == request.CurriculumId);
        if (duplicate)
            return Conflict(new { message = "Эта дисциплина уже закреплена за преподавателем" });

        var workload = new Workload
        {
            TeacherId = request.TeacherId,
            DisciplineId = request.DisciplineId,
            CurriculumId = request.CurriculumId,
            GroupId = request.GroupId,
            TotalQuantityHours = request.TotalQuantityHours
        };

        _db.Workloads.Add(workload);
        await _db.SaveChangesAsync();

        var created = await _db.Workloads
            .AsNoTracking()
            .Include(w => w.Teacher)
            .Include(w => w.Discipline)
            .Include(w => w.Curriculum)
            .Include(w => w.Group)
            .FirstAsync(w => w.Id == workload.Id);

        return StatusCode(StatusCodes.Status201Created, MapWorkload(created));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var workload = await _db.Workloads.FirstOrDefaultAsync(w => w.Id == id);
        if (workload is null)
            return NotFound(new { message = "Нагрузка не найдена" });

        _db.Workloads.Remove(workload);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private static WorkloadDto MapWorkload(Workload workload) => new()
    {
        Id = workload.Id,
        TeacherId = workload.TeacherId,
        TeacherName = FormatTeacherName(workload.Teacher),
        DisciplineId = workload.DisciplineId,
        DisciplineName = workload.Discipline?.NameDiscipline ?? string.Empty,
        CurriculumId = workload.CurriculumId,
        CurriculumName = FormatCurriculumName(workload.Curriculum),
        GroupId = workload.GroupId,
        GroupName = workload.Group?.NumberGroup ?? string.Empty,
        TotalQuantityHours = workload.TotalQuantityHours
    };

    private static string FormatTeacherName(User? user)
    {
        if (user is null)
            return string.Empty;

        var initials = string.Join(" ", new[] { user.FirstName, user.Patronymic }
            .Where(part => !string.IsNullOrWhiteSpace(part))
            .Select(part => $"{char.ToUpperInvariant(part![0])}."));

        // Сначала фамилия, затем инициалы: «Иванова Е. А.».
        var name = $"{user.LastName} {initials}".Trim();
        return string.IsNullOrWhiteSpace(name) ? user.Login : name;
    }

    private static string FormatCurriculumName(Curriculum? curriculum)
    {
        if (curriculum is null)
            return string.Empty;

        return string.IsNullOrWhiteSpace(curriculum.Name)
            ? $"{curriculum.SpecializationId} · {curriculum.Year}"
            : curriculum.Name!;
    }
}
