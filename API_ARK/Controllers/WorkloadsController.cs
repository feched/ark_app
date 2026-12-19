using API_ARK.DTOs;
using ARK_Domain.Entities;
using ARK_Domain.Services;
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

    private const int MinSemester = 1;
    private const int MaxSemester = 12;

    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] int? teacherId,
        [FromQuery] int? disciplineId,
        [FromQuery] int? curriculumId,
        [FromQuery] int? semester = null)
    {
        var query = _db.Workloads
            .AsNoTracking()
            .Include(w => w.Teacher)
            .Include(w => w.Discipline)
            .Include(w => w.Curriculum)
                .ThenInclude(c => c!.Specialization)
            .Include(w => w.Group)
            .Include(w => w.Subgroup)
            .AsQueryable();

        if (teacherId.HasValue)
            query = query.Where(w => w.TeacherId == teacherId.Value);
        if (disciplineId.HasValue)
            query = query.Where(w => w.DisciplineId == disciplineId.Value);
        if (curriculumId.HasValue)
            query = query.Where(w => w.CurriculumId == curriculumId.Value);
        if (semester.HasValue)
            query = query.Where(w => w.SemesterNumber == semester.Value);

        var workloads = await query
            .OrderBy(w => w.Teacher!.LastName)
            .ThenBy(w => w.Discipline!.NameDiscipline)
            .ThenBy(w => w.SemesterNumber)
            .ToListAsync();

        var items = await LoadCurriculumItemsAsync(workloads);
        return Ok(workloads.Select(w =>
            MapWorkload(w, ResolveCurriculumItem(w, items))));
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

        var hasLessonType = !string.IsNullOrWhiteSpace(request.LessonType);
        var lessonType = WorkloadLessonTypes.Normalize(request.LessonType);
        if (hasLessonType && lessonType is null)
            return BadRequest(new { message = "Некорректный вид занятия" });

        if (request.SemesterNumber is < MinSemester or > MaxSemester)
            return BadRequest(new { message = "Некорректный номер семестра" });

        // M14: строки нагрузки по видам занятий и подгруппам.
        if (lessonType is not null)
            return await CreateTypedAsync(request, lessonType);

        // Старый формат без вида занятия сохраняет прежнее поведение.
        return await CreateLegacyAsync(request);
    }

    private async Task<IActionResult> CreateLegacyAsync(WorkloadRequest request)
    {
        var semester = request.SemesterNumber;
        var duplicate = await _db.Workloads
            .AsNoTracking()
            .AnyAsync(w => w.TeacherId == request.TeacherId &&
                           w.DisciplineId == request.DisciplineId &&
                           w.CurriculumId == request.CurriculumId &&
                           ((semester == null && w.SemesterNumber == null) ||
                            (semester != null && w.SemesterNumber == semester)));
        if (duplicate)
            return Conflict(new { message = "Эта дисциплина уже закреплена за преподавателем" });

        var item = await ResolveCurriculumItemAsync(
            request.CurriculumId, request.DisciplineId, request.GroupId);
        var totalHours = item is not null
            ? WorkloadHoursCalculator.GetTotalHours(item)
            : request.TotalQuantityHours;

        var workload = new Workload
        {
            TeacherId = request.TeacherId,
            DisciplineId = request.DisciplineId,
            CurriculumId = request.CurriculumId,
            GroupId = request.GroupId,
            SemesterNumber = semester,
            TotalQuantityHours = totalHours
        };

        _db.Workloads.Add(workload);
        await _db.SaveChangesAsync();

        return StatusCode(
            StatusCodes.Status201Created,
            MapWorkload(await LoadWorkloadAsync(workload.Id), item));
    }

    private async Task<IActionResult> CreateTypedAsync(
        WorkloadRequest request,
        string lessonType)
    {
        var item = await ResolveCurriculumItemAsync(
            request.CurriculumId, request.DisciplineId, request.GroupId);
        if (item is null)
            return BadRequest(new { message = "Дисциплина не найдена в учебном плане" });

        var typeName = WorkloadLessonTypes.NameFor(lessonType);
        var isTheory = lessonType == WorkloadLessonTypes.Theory;
        var typeId = isTheory
            ? WorkloadLessonTypes.TheoryId
            : WorkloadLessonTypes.PracticeId;

        int? subgroupId = null;
        int? groupId = request.GroupId;
        Subgroup? subgroup = null;

        if (isTheory)
        {
            if (request.SubgroupId.HasValue)
                return BadRequest(new { message = "Для теоретических занятий подгруппа не указывается" });
        }
        else if (item.IsSubgrouped)
        {
            if (!request.SubgroupId.HasValue)
            {
                return BadRequest(new
                {
                    message = "Дисциплина делится на подгруппы: для практики выберите подгруппу"
                });
            }

            subgroup = await _db.Subgroups
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == request.SubgroupId.Value);
            if (subgroup is null)
                return BadRequest(new { message = "Подгруппа не найдена" });
            if (request.GroupId.HasValue && subgroup.GroupId != request.GroupId.Value)
                return BadRequest(new { message = "Подгруппа относится к другой группе" });

            subgroupId = subgroup.Id;
            groupId ??= subgroup.GroupId;
        }
        else if (request.SubgroupId.HasValue)
        {
            return BadRequest(new { message = "Дисциплина не делится на подгруппы" });
        }

        var semester = request.SemesterNumber;
        var duplicate = await _db.Workloads
            .AsNoTracking()
            .AnyAsync(w => w.TeacherId == request.TeacherId &&
                           w.DisciplineId == request.DisciplineId &&
                           w.CurriculumId == item.CurriculumId &&
                           w.TypeLessonsId == typeId &&
                           ((groupId == null && w.GroupId == null) ||
                            (groupId != null && w.GroupId == groupId)) &&
                           ((subgroupId == null && w.SubgroupId == null) ||
                            (subgroupId != null && w.SubgroupId == subgroupId)) &&
                           ((semester == null && w.SemesterNumber == null) ||
                            (semester != null && w.SemesterNumber == semester)));
        if (duplicate)
            return Conflict(new { message = "Этот вид занятия уже закреплён за преподавателем" });

        var planned = isTheory
            ? WorkloadHoursCalculator.GetPlannedTheoryHours(item)
            : WorkloadHoursCalculator.GetPlannedPracticeHours(item);
        var scopeLabel = subgroupId.HasValue
            ? $"для подгруппы {subgroup!.NumberSubgroup}"
            : isTheory
                ? "по теории"
                : "по практике";

        if (planned <= 0)
        {
            return BadRequest(new
            {
                message = $"В учебном плане не предусмотрены часы {scopeLabel} ({typeName})"
            });
        }

        var existingHours = await _db.Workloads
            .AsNoTracking()
            .Where(w => w.DisciplineId == request.DisciplineId &&
                        w.CurriculumId == item.CurriculumId &&
                        w.TypeLessonsId == typeId &&
                        ((groupId == null && w.GroupId == null) ||
                         (groupId != null && w.GroupId == groupId)) &&
                        ((subgroupId == null && w.SubgroupId == null) ||
                         (subgroupId != null && w.SubgroupId == subgroupId)))
            .SumAsync(w => (int?)w.TotalQuantityHours) ?? 0;

        var remaining = planned - existingHours;
        if (remaining <= 0)
        {
            return BadRequest(new
            {
                message = $"Превышен лимит часов {scopeLabel}: план {planned} ч, уже распределено {existingHours} ч."
            });
        }

        var requested = request.TotalQuantityHours ?? remaining;
        if (requested <= 0)
            return BadRequest(new { message = "Количество часов должно быть положительным" });

        if (requested > remaining)
        {
            return BadRequest(new
            {
                message = $"Превышен лимит часов {scopeLabel}: план {planned} ч, уже распределено {existingHours} ч, доступно {remaining} ч."
            });
        }

        var workload = new Workload
        {
            TeacherId = request.TeacherId,
            DisciplineId = request.DisciplineId,
            CurriculumId = item.CurriculumId,
            GroupId = groupId,
            SubgroupId = subgroupId,
            TypeLessonsId = typeId,
            SemesterNumber = semester,
            TotalQuantityHours = requested
        };

        _db.Workloads.Add(workload);
        await _db.SaveChangesAsync();

        return StatusCode(
            StatusCodes.Status201Created,
            MapWorkload(await LoadWorkloadAsync(workload.Id), item));
    }

    private Task<Workload> LoadWorkloadAsync(int id) =>
        _db.Workloads
            .AsNoTracking()
            .Include(w => w.Teacher)
            .Include(w => w.Discipline)
            .Include(w => w.Curriculum)
                .ThenInclude(c => c!.Specialization)
            .Include(w => w.Group)
            .Include(w => w.Subgroup)
            .FirstAsync(w => w.Id == id);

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

    // --- Допуск преподавателей к специальностям ---

    [HttpGet("specializations")]
    public async Task<IActionResult> GetSpecializations([FromQuery] int? teacherId)
    {
        var query = _db.TeacherSpecializations
            .AsNoTracking()
            .Include(ts => ts.Teacher)
            .Include(ts => ts.Specialization)
            .AsQueryable();

        if (teacherId.HasValue)
            query = query.Where(ts => ts.TeacherId == teacherId.Value);

        var bindings = await query
            .OrderBy(ts => ts.Teacher!.LastName)
            .ThenBy(ts => ts.Specialization!.CodeSpecialization)
            .ToListAsync();

        return Ok(bindings.Select(MapTeacherSpecialization));
    }

    [HttpPost("specializations")]
    public async Task<IActionResult> CreateSpecialization(
        [FromBody] TeacherSpecializationRequest request)
    {
        if (request.TeacherId <= 0)
            return BadRequest(new { message = "Выберите преподавателя" });
        if (request.SpecializationId <= 0)
            return BadRequest(new { message = "Выберите специальность" });

        var teacher = await _db.Users
            .AsNoTracking()
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Id == request.TeacherId);
        if (teacher is null || teacher.Role?.NameRole != "Teacher")
            return BadRequest(new { message = "Преподаватель не найден" });

        if (!await _db.Specializations.AsNoTracking()
                .AnyAsync(s => s.Id == request.SpecializationId))
        {
            return BadRequest(new { message = "Специальность не найдена" });
        }

        var duplicate = await _db.TeacherSpecializations
            .AsNoTracking()
            .AnyAsync(ts => ts.TeacherId == request.TeacherId &&
                            ts.SpecializationId == request.SpecializationId);
        if (duplicate)
            return Conflict(new { message = "Эта специальность уже закреплена за преподавателем" });

        var binding = new TeacherSpecialization
        {
            TeacherId = request.TeacherId,
            SpecializationId = request.SpecializationId
        };

        _db.TeacherSpecializations.Add(binding);
        await _db.SaveChangesAsync();

        var created = await _db.TeacherSpecializations
            .AsNoTracking()
            .Include(ts => ts.Teacher)
            .Include(ts => ts.Specialization)
            .FirstAsync(ts => ts.Id == binding.Id);

        return StatusCode(StatusCodes.Status201Created, MapTeacherSpecialization(created));
    }

    [HttpDelete("specializations/{id:int}")]
    public async Task<IActionResult> DeleteSpecialization(int id)
    {
        var binding = await _db.TeacherSpecializations.FirstOrDefaultAsync(ts => ts.Id == id);
        if (binding is null)
            return NotFound(new { message = "Закрепление специальности не найдено" });

        _db.TeacherSpecializations.Remove(binding);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private async Task<List<CurriculumItem>> LoadCurriculumItemsAsync(
        IReadOnlyCollection<Workload> workloads)
    {
        var disciplineIds = workloads
            .Where(w => w.DisciplineId.HasValue)
            .Select(w => w.DisciplineId!.Value)
            .Distinct()
            .ToList();

        if (disciplineIds.Count == 0)
            return new List<CurriculumItem>();

        return await _db.CurriculumItems
            .AsNoTracking()
            .Include(i => i.SemesterLoads)
            .Where(i => disciplineIds.Contains(i.DisciplineId))
            .OrderBy(i => i.Index)
            .ThenBy(i => i.Id)
            .ToListAsync();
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

        // Старые закрепления могли не хранить учебный план: берём строку
        // с наибольшей рассчитанной нагрузкой, чтобы не потерять часы.
        return candidates
            .OrderByDescending(WorkloadHoursCalculator.GetTotalHours)
            .ThenBy(i => i.Index)
            .First();
    }

    private async Task<CurriculumItem?> ResolveCurriculumItemAsync(
        int? curriculumId,
        int disciplineId,
        int? groupId)
    {
        var candidates = await _db.CurriculumItems
            .AsNoTracking()
            .Include(i => i.SemesterLoads)
            .Where(i => i.DisciplineId == disciplineId)
            .OrderBy(i => i.Index)
            .ThenBy(i => i.Id)
            .ToListAsync();

        if (candidates.Count == 0)
            return null;

        if (curriculumId.HasValue)
        {
            return candidates.FirstOrDefault(i =>
                i.CurriculumId == curriculumId.Value);
        }

        if (groupId.HasValue)
        {
            var group = await _db.Groups.AsNoTracking()
                .FirstOrDefaultAsync(g => g.Id == groupId.Value);
            if (group is not null)
            {
                var groupCurriculumId = await _db.Curricula.AsNoTracking()
                    .Where(c => c.SpecializationId == group.SpecializationId &&
                                c.Year == group.YearAdmission.Year)
                    .OrderByDescending(c => c.Items.Count)
                    .ThenByDescending(c => c.Id)
                    .Select(c => (int?)c.Id)
                    .FirstOrDefaultAsync();

                if (groupCurriculumId.HasValue)
                {
                    var exact = candidates.FirstOrDefault(i =>
                        i.CurriculumId == groupCurriculumId.Value);
                    if (exact is not null)
                        return exact;
                }
            }
        }

        return candidates
            .OrderByDescending(WorkloadHoursCalculator.GetTotalHours)
            .ThenBy(i => i.Index)
            .First();
    }

    private static WorkloadDto MapWorkload(Workload workload, CurriculumItem? item = null)
    {
        var isTyped = WorkloadLessonTypes.IsTypedId(workload.TypeLessonsId);
        int? totalHours = isTyped
            ? workload.TotalQuantityHours
            : item is not null
                ? WorkloadHoursCalculator.GetTotalHours(item)
                : workload.TotalQuantityHours;
        var baseHours = item is not null
            ? WorkloadHoursCalculator.GetBaseHours(item)
            : workload.TotalQuantityHours ?? 0;

        return new WorkloadDto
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
            TotalQuantityHours = totalHours,
            IsSubgrouped = item?.IsSubgrouped ?? false,
            PracticalHours = item is not null
                ? WorkloadHoursCalculator.GetPracticalHours(item)
                : 0,
            BaseHours = baseHours,
            LessonType = WorkloadLessonTypes.CodeForId(workload.TypeLessonsId) ?? string.Empty,
            LessonTypeName = WorkloadLessonTypes.NameForId(workload.TypeLessonsId),
            SubgroupId = workload.SubgroupId,
            SubgroupNumber = workload.Subgroup?.NumberSubgroup ?? string.Empty,
            SemesterNumber = workload.SemesterNumber
        };
    }

    private static TeacherSpecializationDto MapTeacherSpecialization(
        TeacherSpecialization binding) => new()
    {
        Id = binding.Id,
        TeacherId = binding.TeacherId,
        TeacherName = FormatTeacherName(binding.Teacher),
        SpecializationId = binding.SpecializationId,
        CodeSpecialization = binding.Specialization?.CodeSpecialization ?? string.Empty,
        NameSpecialization = binding.Specialization?.NameSpecialization ?? string.Empty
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

        var specialization = curriculum.Specialization;
        var specializationLabel = specialization is null
            ? string.Empty
            : !string.IsNullOrWhiteSpace(specialization.CodeSpecialization)
                ? specialization.CodeSpecialization.Trim()
                : specialization.NameSpecialization?.Trim() ?? string.Empty;

        var prefix = string.IsNullOrWhiteSpace(curriculum.Name)
            ? specializationLabel
            : string.IsNullOrWhiteSpace(specializationLabel)
                ? curriculum.Name!.Trim()
                : $"{curriculum.Name!.Trim()} · {specializationLabel}";

        return string.IsNullOrWhiteSpace(prefix)
            ? $"План #{curriculum.Id} · {curriculum.Year}"
            : $"{prefix} · {curriculum.Year}";
    }
}
