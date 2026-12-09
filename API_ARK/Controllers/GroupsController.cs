using API_ARK.DTOs;
using API_ARK.Services;
using ARK_Domain.Entities;
using ARK_Domain.Services;
using ARK_Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_ARK.Controllers;

[ApiController]
[Route("api/[controller]")]
public class GroupsController : ControllerBase
{
    private readonly AppDbContext _db;

    public GroupsController(AppDbContext db)
    {
        _db = db;
    }

    // Список групп нужен и публичному расписанию, поэтому чтение открыто.
    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> GetGroups(
        [FromQuery] int? corpusId,
        [FromQuery] DateOnly? date)
    {
        var query = _db.Groups.AsNoTracking().AsQueryable();

        if (corpusId.HasValue)
            query = query.Where(g => g.CorpusId == corpusId.Value);

        // Расписание показывает только группы текущего учебного года:
        // «102-26» и «102-27» — разные записи, вместе они не смешиваются.
        if (date.HasValue)
        {
            var academicYear = AcademicYear.StartYear(date.Value);
            query = query.Where(g => g.YearAdmission.Year == academicYear);
        }

        var groups = await query
            .OrderBy(g => g.NumberGroup)
            .Select(g => new
            {
                Id = g.Id,
                NumberGroup = g.NumberGroup,
                ShortName = g.Specialization != null ? g.Specialization.ShortName : string.Empty,
                CorpusId = g.CorpusId,
                CorpusName = g.Corpus != null ? g.Corpus.NameCorpus : string.Empty,
                CourseId = g.CourseId,
                CourseName = g.Course != null ? g.Course.NameCourse : string.Empty,
                SpecializationId = g.SpecializationId,
                SpecializationName = g.Specialization != null ? g.Specialization.NameSpecialization : string.Empty,
                YearAdmission = g.YearAdmission
            })
            .ToListAsync();

        return Ok(groups);
    }

    [AllowAnonymous]
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetGroup(int id)
    {
        var group = await _db.Groups
            .AsNoTracking()
            .Include(g => g.Corpus)
            .Include(g => g.Course)
            .Include(g => g.Specialization)
            .FirstOrDefaultAsync(g => g.Id == id);

        return group is null
            ? NotFound(new { message = "Группа не найдена" })
            : Ok(new
            {
                Id = group.Id,
                NumberGroup = group.NumberGroup,
                ShortName = group.Specialization?.ShortName ?? string.Empty,
                CorpusId = group.CorpusId,
                CorpusName = group.Corpus?.NameCorpus ?? string.Empty,
                CourseId = group.CourseId,
                CourseName = group.Course?.NameCourse ?? string.Empty,
                SpecializationId = group.SpecializationId,
                SpecializationName = group.Specialization?.NameSpecialization ?? string.Empty,
                YearAdmission = group.YearAdmission
            });
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("{id:int}/dependencies")]
    public async Task<IActionResult> GetDependencies(int id)
    {
        var group = await _db.Groups.AsNoTracking().FirstOrDefaultAsync(g => g.Id == id);
        if (group is null)
            return NotFound(new { message = "Группа не найдена" });

        var entries = await _db.ScheduleEntries.CountAsync(e => e.GroupId == id);
        var subgroups = await _db.Subgroups.CountAsync(s => s.GroupId == id);
        return Ok(DependencyHelper.Build(
            ("уроков в расписании", entries),
            ("подгрупп", subgroups)));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> CreateGroup([FromBody] CreateGroupRequest request)
    {
        var error = await ValidateAsync(request);
        if (error is not null)
            return BadRequest(new { message = error });

        var newGroup = new Group
        {
            NumberGroup = request.NumberGroup.Trim(),
            CorpusId = request.CorpusId,
            SpecializationId = request.SpecializationId,
            CourseId = request.CourseId,
            // Храним 1 сентября учебного года набора — по нему группа
            // попадает в расписание соответствующего периода.
            YearAdmission = AcademicYear.Start(request.YearAdmission ?? DateTime.UtcNow)
        };

        _db.Groups.Add(newGroup);
        await _db.SaveChangesAsync();

        return Ok(new { message = "Группа успешно создана", id = newGroup.Id });
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> UpdateGroup(int id, [FromBody] CreateGroupRequest request)
    {
        var group = await _db.Groups.FirstOrDefaultAsync(g => g.Id == id);
        if (group is null)
            return NotFound(new { message = "Группа не найдена" });

        var error = await ValidateAsync(request, id, group.YearAdmission);
        if (error is not null)
            return BadRequest(new { message = error });

        group.NumberGroup = request.NumberGroup.Trim();
        group.CorpusId = request.CorpusId;
        group.SpecializationId = request.SpecializationId;
        group.CourseId = request.CourseId;
        if (request.YearAdmission.HasValue)
            group.YearAdmission = AcademicYear.Start(request.YearAdmission.Value);

        await _db.SaveChangesAsync();
        return Ok(new { id = group.Id });
    }

    [Authorize(Roles = "Admin")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteGroup(int id, [FromQuery] bool cascade = false)
    {
        var group = await _db.Groups.FirstOrDefaultAsync(g => g.Id == id);
        if (group is null)
            return NotFound(new { message = "Группа не найдена" });

        var entries = await _db.ScheduleEntries.CountAsync(e => e.GroupId == id);
        var subgroups = await _db.Subgroups.CountAsync(s => s.GroupId == id);
        if ((entries > 0 || subgroups > 0) && !cascade)
            return Conflict(DependencyHelper.Build(
                ("уроков в расписании", entries),
                ("подгрупп", subgroups)));

        if (entries > 0)
        {
            var related = await _db.ScheduleEntries.Where(e => e.GroupId == id).ToListAsync();
            _db.ScheduleEntries.RemoveRange(related);
        }

        if (subgroups > 0)
        {
            var related = await _db.Subgroups.Where(s => s.GroupId == id).ToListAsync();
            _db.Subgroups.RemoveRange(related);
        }

        _db.Groups.Remove(group);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private async Task<string?> ValidateAsync(
        CreateGroupRequest request,
        int? excludedId = null,
        DateTime? existingAdmission = null)
    {
        if (string.IsNullOrWhiteSpace(request.NumberGroup))
            return "Номер группы обязателен";

        if (!await _db.Corpus.AnyAsync(c => c.Id == request.CorpusId))
            return "Корпус не найден";
        if (!await _db.Specializations.AnyAsync(s => s.Id == request.SpecializationId))
            return "Специальность не найдена";
        if (!await _db.Courses.AnyAsync(c => c.Id == request.CourseId))
            return "Курс не найден";

        var number = request.NumberGroup.Trim();
        var normalized = number.ToLower();
        var admission = request.YearAdmission ?? existingAdmission ?? DateTime.UtcNow;
        var admissionYear = AcademicYear.StartYear(admission);

        // Номер уникален только внутри учебного года: «102-26» и «102-27»
        // — это разные группы. Сравниваем без учёта регистра и пробелов.
        var duplicate = await _db.Groups.AnyAsync(g =>
            g.NumberGroup.Trim().ToLower() == normalized &&
            g.YearAdmission.Year == admissionYear &&
            (!excludedId.HasValue || g.Id != excludedId.Value));

        return duplicate ? "Группа с таким номером уже существует в этом учебном году" : null;
    }
}
