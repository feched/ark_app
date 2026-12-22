using System.Security.Claims;
using ARK_Domain.Entities;
using ARK_Domain.Services;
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

        var workloads = await _db.Workloads
            .AsNoTracking()
            .Include(w => w.Discipline)
            .Include(w => w.Group)
            .Where(w => w.TeacherId == id && w.DisciplineId != null)
            .ToListAsync();

        var disciplineIds = entries
            .Select(e => e.DisciplineId)
            .Concat(workloads.Select(w => w.DisciplineId!.Value))
            .Distinct()
            .ToList();

        var items = disciplineIds.Count == 0
            ? new List<CurriculumItem>()
            : await _db.CurriculumItems
                .AsNoTracking()
                .Include(i => i.SemesterLoads)
                .Where(i => disciplineIds.Contains(i.DisciplineId))
                .OrderBy(i => i.Index)
                .ThenBy(i => i.Id)
                .ToListAsync();

        var rows = new Dictionary<int, TeacherDisciplineAccumulator>();

        // M17: часы «Разговоров о важном» не задаются нагрузкой, а считаются
        // по фактически поставленным в расписание урокам.
        var rvDisciplineIds = (await _db.Disciplines
                .AsNoTracking()
                .Where(d => d.IsRv)
                .Select(d => d.Id)
                .ToListAsync())
            .ToHashSet();

        foreach (var entry in entries.Where(e => e.Discipline is not null))
        {
            if (!rows.TryGetValue(entry.DisciplineId, out var row))
            {
                row = new TeacherDisciplineAccumulator
                {
                    DisciplineId = entry.DisciplineId,
                    Discipline = entry.Discipline?.NameDiscipline ?? string.Empty
                };
                rows[entry.DisciplineId] = row;
            }

            var groupNumber = entry.Group?.NumberGroup ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(groupNumber))
                row.Groups.Add(groupNumber);

            if (rvDisciplineIds.Contains(entry.DisciplineId))
            {
                row.IsRv = true;
                row.TotalHours = (row.TotalHours ?? 0) +
                                 CurriculumValidationService.AcademicHoursPerLesson;
            }
        }

        foreach (var workload in workloads)
        {
            if (!workload.DisciplineId.HasValue)
                continue;

            var disciplineId = workload.DisciplineId.Value;
            if (!rows.TryGetValue(disciplineId, out var row))
            {
                row = new TeacherDisciplineAccumulator
                {
                    DisciplineId = disciplineId,
                    Discipline = workload.Discipline?.NameDiscipline ?? string.Empty
                };
                rows[disciplineId] = row;
            }

            var groupNumber = workload.Group?.NumberGroup ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(groupNumber))
                row.Groups.Add(groupNumber);

            var item = ResolveCurriculumItem(workload, items);
            var hours = WorkloadLessonTypes.IsTypedId(workload.TypeLessonsId)
                ? workload.TotalQuantityHours ?? 0
                : item is not null
                    ? WorkloadHoursCalculator.GetTotalHours(item)
                    : workload.TotalQuantityHours ?? 0;
            row.TotalHours = (row.TotalHours ?? 0) + hours;
            row.IsSubgrouped |= item?.IsSubgrouped ?? false;
        }

        var disciplines = rows.Values
            .Where(d => !string.IsNullOrWhiteSpace(d.Discipline))
            .OrderBy(d => d.Discipline)
            .Select(d => new TeacherDisciplineDto
            {
                DisciplineId = d.DisciplineId,
                Discipline = d.Discipline,
                Groups = d.Groups
                    .OrderBy(number => number)
                    .ToList(),
                TotalHours = d.TotalHours,
                IsSubgrouped = d.IsSubgrouped,
                IsRv = d.IsRv
            })
            .ToList();

        return Ok(new TeacherDisciplinesDto
        {
            TeacherId = teacher.Id,
            TeacherName = FormatFullName(teacher),
            Disciplines = disciplines
        });
    }

    private static CurriculumItem? ResolveCurriculumItem(
        Workload workload,
        IReadOnlyCollection<CurriculumItem> items)
    {
        if (!workload.DisciplineId.HasValue)
            return null;

        var candidates = items
            .Where(i => i.DisciplineId == workload.DisciplineId.Value)
            .ToList();

        if (candidates.Count == 0)
            return null;

        if (workload.CurriculumId.HasValue)
        {
            return candidates.FirstOrDefault(i =>
                i.CurriculumId == workload.CurriculumId.Value);
        }

        return candidates
            .OrderByDescending(WorkloadHoursCalculator.GetTotalHours)
            .ThenBy(i => i.Index)
            .First();
    }

    private sealed class TeacherDisciplineAccumulator
    {
        public int DisciplineId { get; init; }
        public string Discipline { get; init; } = string.Empty;
        public HashSet<string> Groups { get; } = new();
        public int? TotalHours { get; set; }
        public bool IsSubgrouped { get; set; }
        public bool IsRv { get; set; }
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
        public int? TotalHours { get; set; }
        public bool IsSubgrouped { get; set; }
        public bool IsRv { get; set; }
        public bool HasHours => TotalHours.HasValue;
        public string HoursLabel => TotalHours.HasValue
            ? $"{TotalHours.Value} ч." + (IsSubgrouped ? " · по подгруппам" : string.Empty)
            : string.Empty;
        public string SubgroupMarker => IsSubgrouped ? "по подгруппам" : string.Empty;
    }
}
