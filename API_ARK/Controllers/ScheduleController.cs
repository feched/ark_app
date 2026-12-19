using System.Globalization;
using System.Security.Claims;
using API_ARK.DTOs;
using ARK_Domain.Entities;
using ARK_Domain.Services;
using ARK_Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_ARK.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ScheduleController : ControllerBase
{
    private const int FirstStudyDay = 1; // понедельник
    private const int LastStudyDay = 6;  // суббота
    private const int MinSemester = 1;
    private const int MaxSemester = 12;
    private const string HoursLimitMessage =
        "Превышен лимит часов по дисциплине согласно учебному плану";

    private readonly AppDbContext _db;

    public ScheduleController(AppDbContext db)
    {
        _db = db;
    }

    // --- Чтение расписания (публичное) ---

    [AllowAnonymous]
    [HttpGet("group/{groupId:int}")]
    public async Task<IActionResult> GetGroupSchedule(
        int groupId,
        [FromQuery] DateOnly? date,
        [FromQuery] int? semester)
    {
        var group = await _db.Groups
            .AsNoTracking()
            .Include(g => g.Corpus)
            .FirstOrDefaultAsync(g => g.Id == groupId);

        if (group is null)
            return NotFound(new { message = "Группа не найдена" });

        var weekStart = GetWeekStart(date ?? DateOnly.FromDateTime(DateTime.UtcNow));
        var weekEnd = GetWeekEnd(weekStart);

        var lessons = await _db.Lessons
            .AsNoTracking()
            .Where(l => l.CorpusId == group.CorpusId)
            .OrderBy(l => l.NumberLesson)
            .ToListAsync();

        var entries = await _db.ScheduleEntries
            .AsNoTracking()
            .Include(e => e.Lesson)
            .Include(e => e.Group)
            .Include(e => e.Subgroup)
            .Include(e => e.Teacher)
            .Include(e => e.Cabinet).ThenInclude(c => c!.Corpus)
            .Include(e => e.Discipline)
            .Where(e => e.GroupId == groupId &&
                        e.Date >= weekStart &&
                        e.Date <= weekEnd &&
                        (!semester.HasValue || e.SemesterNumber == semester.Value))
            .OrderBy(e => e.Date)
            .ThenBy(e => e.Lesson!.NumberLesson)
            .ToListAsync();

        return Ok(new GroupScheduleDto
        {
            GroupId = group.Id,
            GroupNumber = group.NumberGroup,
            CorpusId = group.CorpusId,
            WeekStart = FormatDate(weekStart),
            Lessons = lessons.Select(MapLesson).ToList(),
            Days = BuildDays(entries, weekStart)
        });
    }

    /// <summary>
    /// Расписание преподавателя по явному идентификатору. Доступно методисту
    /// и администратору; сам преподаватель пользуется <c>teacher/me</c>.
    /// </summary>
    [Authorize(Roles = "Methodologist,Admin")]
    [HttpGet("teacher/{teacherId:int}")]
    public async Task<IActionResult> GetTeacherSchedule(
        int teacherId,
        [FromQuery] DateOnly? date,
        [FromQuery] int? semester)
    {
        var teacher = await _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == teacherId);

        if (teacher is null)
            return NotFound(new { message = "Преподаватель не найден" });

        return Ok(await BuildTeacherScheduleAsync(teacher, date, semester));
    }

    /// <summary>
    /// Личное расписание преподавателя. Идентификатор берётся из JWT
    /// (<see cref="ClaimTypes.NameIdentifier"/>), поэтому подставить чужой
    /// идентификатор в URL нельзя.
    /// </summary>
    [Authorize(Roles = "Teacher")]
    [HttpGet("teacher/me")]
    public async Task<IActionResult> GetMyTeacherSchedule(
        [FromQuery] DateOnly? date,
        [FromQuery] int? semester)
    {
        var rawId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!int.TryParse(rawId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var teacherId))
            return Unauthorized(new { message = "Не удалось определить пользователя" });

        var teacher = await _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == teacherId);

        if (teacher is null)
            return NotFound(new { message = "Преподаватель не найден" });

        return Ok(await BuildTeacherScheduleAsync(teacher, date, semester));
    }

    [AllowAnonymous]
    [HttpGet("corpus/{corpusId:int}")]
    public async Task<IActionResult> GetCorpusSchedule(
        int corpusId,
        [FromQuery] DateOnly? date,
        [FromQuery] int? semester)
    {
        var corpus = await _db.Corpus
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == corpusId);

        if (corpus is null)
            return NotFound(new { message = "Корпус не найден" });

        var day = date ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var dayOfWeek = ToIsoDayOfWeek(day);

        var lessons = await _db.Lessons
            .AsNoTracking()
            .Where(l => l.CorpusId == corpusId)
            .OrderBy(l => l.NumberLesson)
            .ToListAsync();

        var groups = await _db.Groups
            .AsNoTracking()
            .Include(g => g.Course)
            .Where(g => g.CorpusId == corpusId)
            .OrderBy(g => g.NumberGroup)
            .ToListAsync();

        var groupIds = groups.Select(g => g.Id).ToList();

        var entries = await _db.ScheduleEntries
            .AsNoTracking()
            .Include(e => e.Lesson)
            .Include(e => e.Group)
            .Include(e => e.Subgroup)
            .Include(e => e.Teacher)
            .Include(e => e.Cabinet).ThenInclude(c => c!.Corpus)
            .Include(e => e.Discipline)
            .Where(e => groupIds.Contains(e.GroupId) &&
                        e.Date == day &&
                        (!semester.HasValue || e.SemesterNumber == semester.Value))
            .OrderBy(e => e.Date)
            .ThenBy(e => e.Lesson!.NumberLesson)
            .ToListAsync();

        var entriesByGroup = entries
            .GroupBy(e => e.GroupId)
            .ToDictionary(g => g.Key, g => g.Select(MapEntry).ToList());

        return Ok(new CorpusScheduleDto
        {
            CorpusId = corpus.Id,
            CorpusName = corpus.NameCorpus,
            Date = FormatDate(day),
            DayOfWeek = dayOfWeek,
            Lessons = lessons.Select(MapLesson).ToList(),
            Groups = groups.Select(g => new CorpusScheduleGroupDto
            {
                GroupId = g.Id,
                NumberGroup = g.NumberGroup,
                CourseName = g.Course?.NameCourse ?? string.Empty,
                Entries = entriesByGroup.GetValueOrDefault(g.Id) ?? new List<ScheduleEntryDto>()
            }).ToList()
        });
    }

    // --- Часы учебного плана ---

    [Authorize(Roles = "Methodologist,Admin")]
    [HttpGet("remaining-hours")]
    public async Task<IActionResult> GetRemainingHours(
        [FromQuery] int groupId,
        [FromQuery] int disciplineId,
        [FromQuery] int semester)
    {
        if (semester is < MinSemester or > MaxSemester)
            return BadRequest(new { message = "Некорректный номер семестра" });

        var group = await _db.Groups.AsNoTracking()
            .FirstOrDefaultAsync(g => g.Id == groupId);
        if (group is null)
            return NotFound(new { message = "Группа не найдена" });

        if (!await _db.Disciplines.AsNoTracking().AnyAsync(d => d.Id == disciplineId))
            return NotFound(new { message = "Дисциплина не найдена" });

        var plan = await GetPlannedHoursAsync(group, disciplineId, semester);
        var lessonsScheduled = await CountScheduledLessonsAsync(
            groupId, disciplineId, semester, null);
        var scheduledHours = CurriculumValidationService.CalculateScheduledHours(lessonsScheduled);

        return Ok(new RemainingHoursDto
        {
            GroupId = groupId,
            DisciplineId = disciplineId,
            SemesterNumber = semester,
            HasPlan = plan.DisciplineInPlan,
            IsSubgrouped = plan.IsSubgrouped,
            PlannedHours = plan.PlannedHours,
            ScheduledHours = scheduledHours,
            RemainingHours = CurriculumValidationService.CalculateRemainingHours(
                plan.PlannedHours, lessonsScheduled),
            LessonsScheduled = lessonsScheduled,
            LessonsRemaining = CurriculumValidationService.CalculateRemainingLessons(
                plan.PlannedHours, lessonsScheduled),
            HoursPerLesson = CurriculumValidationService.AcademicHoursPerLesson
        });
    }

    [Authorize(Roles = "Methodologist,Admin")]
    [HttpGet("curriculum")]
    public async Task<IActionResult> GetCurriculum(
        [FromQuery] int groupId,
        [FromQuery] int semester)
    {
        if (semester is < MinSemester or > MaxSemester)
            return BadRequest(new { message = "Некорректный номер семестра" });

        var group = await _db.Groups.AsNoTracking()
            .FirstOrDefaultAsync(g => g.Id == groupId);
        if (group is null)
            return NotFound(new { message = "Группа не найдена" });

        var curriculum = await FindGroupCurriculumAsync(group);
        if (curriculum is null)
        {
            return Ok(new ScheduleCurriculumDto
            {
                HasPlan = false,
                SemesterNumber = semester,
                HoursPerLesson = CurriculumValidationService.AcademicHoursPerLesson
            });
        }

        var items = await _db.CurriculumItems
            .AsNoTracking()
            .Include(i => i.Discipline)
            .Include(i => i.SemesterLoads)
            .Where(i => i.CurriculumId == curriculum.Id)
            .OrderBy(i => i.Index)
            .ToListAsync();

        var scheduledDisciplineIds = await _db.ScheduleEntries
            .AsNoTracking()
            .Where(e => e.GroupId == groupId && e.SemesterNumber == semester)
            .Select(e => e.DisciplineId)
            .ToListAsync();

        var scheduledCounts = scheduledDisciplineIds
            .GroupBy(id => id)
            .ToDictionary(g => g.Key, g => g.Count());

        var disciplines = items
            .Select(item => new
            {
                Item = item,
                Planned = item.SemesterLoads
                    .Where(load => load.SemesterNumber == semester)
                    .Sum(load => load.Hours)
            })
            .Where(x => x.Planned > 0)
            .Select(x =>
            {
                var lessons = scheduledCounts.GetValueOrDefault(x.Item.DisciplineId);
                return new ScheduleCurriculumDisciplineDto
                {
                    DisciplineId = x.Item.DisciplineId,
                    DisciplineName = x.Item.Discipline?.NameDiscipline ?? string.Empty,
                    Code = x.Item.Code,
                    IsSubgrouped = x.Item.IsSubgrouped,
                    PlannedHours = x.Planned,
                    ScheduledHours = CurriculumValidationService.CalculateScheduledHours(lessons),
                    RemainingHours = CurriculumValidationService.CalculateRemainingHours(
                        x.Planned, lessons),
                    LessonsScheduled = lessons,
                    LessonsRemaining = CurriculumValidationService.CalculateRemainingLessons(
                        x.Planned, lessons)
                };
            })
            .ToList();

        return Ok(new ScheduleCurriculumDto
        {
            HasPlan = true,
            CurriculumId = curriculum.Id,
            CurriculumName = curriculum.Name,
            SemesterNumber = semester,
            HoursPerLesson = CurriculumValidationService.AcademicHoursPerLesson,
            Disciplines = disciplines
        });
    }

    // --- Генерация черновика расписания ---

    [Authorize(Roles = "Methodologist,Admin")]
    [HttpPost("generate-draft")]
    public async Task<IActionResult> GenerateDraft([FromBody] GenerateDraftRequest request)
    {
        if (request.SemesterNumber is < MinSemester or > MaxSemester)
            return BadRequest(new { message = "Некорректный номер семестра" });

        var group = await _db.Groups
            .AsNoTracking()
            .Include(g => g.Corpus)
            .FirstOrDefaultAsync(g => g.Id == request.GroupId);
        if (group is null)
            return NotFound(new { message = "Группа не найдена" });

        var weekStart = GetWeekStart(request.Date ?? DateOnly.FromDateTime(DateTime.UtcNow));

        var curriculum = await FindGroupCurriculumAsync(group);
        if (curriculum is null)
            return BadRequest(new { message = "Учебный план группы не найден" });

        var items = await _db.CurriculumItems
            .AsNoTracking()
            .Include(i => i.Discipline)
            .Include(i => i.SemesterLoads)
            .Where(i => i.CurriculumId == curriculum.Id)
            .OrderBy(i => i.Index)
            .ToListAsync();

        var weekEnd = GetWeekEnd(weekStart);

        var existing = await _db.ScheduleEntries
            .AsNoTracking()
            .Where(e => e.Date >= weekStart && e.Date <= weekEnd)
            .ToListAsync();

        var scheduledCounts = existing
            .Where(e => e.GroupId == group.Id && e.SemesterNumber == request.SemesterNumber)
            .GroupBy(e => e.DisciplineId)
            .ToDictionary(g => g.Key, g => g.Count());

        var demands = items
            .Select(item => new
            {
                item.DisciplineId,
                Hours = item.SemesterLoads
                    .Where(load => load.SemesterNumber == request.SemesterNumber)
                    .Sum(load => load.Hours)
            })
            .Where(x => x.Hours > 0)
            .Select(x => new ScheduleDemand(
                x.DisciplineId,
                CurriculumValidationService.CalculateRemainingLessons(
                    x.Hours,
                    scheduledCounts.GetValueOrDefault(x.DisciplineId))))
            .Where(d => d.RequiredLessons > 0)
            .ToList();

        if (demands.Count == 0)
        {
            var hasSemesterHours = items.Any(item => item.SemesterLoads
                .Any(load => load.SemesterNumber == request.SemesterNumber && load.Hours > 0));

            if (!hasSemesterHours)
                return BadRequest(new { message = "В учебном плане нет часов на выбранный семестр" });

            return Ok(new GenerateDraftResponse
            {
                GroupId = group.Id,
                GroupNumber = group.NumberGroup,
                SemesterNumber = request.SemesterNumber,
                HasPlan = true,
                CurriculumId = curriculum.Id,
                CurriculumName = curriculum.Name,
                Message = "Все часы учебного плана на этот семестр уже распределены.",
                WeekStart = FormatDate(weekStart)
            });
        }

        var lessons = await _db.Lessons
            .AsNoTracking()
            .Where(l => l.CorpusId == group.CorpusId)
            .OrderBy(l => l.NumberLesson)
            .ToListAsync();

        var slots = lessons
            .Select(l => new ScheduleSlot(l.Id, ParseLessonNumber(l.NumberLesson)))
            .Where(s => s.LessonNumber is >= 1 and <= ScheduleGeneratorService.MaxLessonNumber)
            .ToList();

        var teacherIds = await _db.Users
            .AsNoTracking()
            .Where(u => u.Role != null && u.Role.NameRole == "Teacher")
            .OrderBy(u => u.Id)
            .Select(u => u.Id)
            .ToListAsync();

        var cabinetIds = await _db.Cabinets
            .AsNoTracking()
            .Where(c => c.CorpusId == group.CorpusId || c.CorpusId == null)
            .OrderBy(c => c.NumCab)
            .Select(c => c.Id)
            .ToListAsync();

        // Генератор тоже учитывает нагрузку: преподаватель, закреплённый за
        // дисциплинами, не должен попадать на чужие дисциплины. Практика,
        // закреплённая только за конкретной подгруппой, не может вести
        // занятия всей группы, поэтому такие строки пропускаем. Учитываем
        // также семестр и группу: закрепление в другом семестре/группе не
        // даёт права вести дисциплину здесь.
        var teachersWithAnyWorkload = await _db.Workloads
            .AsNoTracking()
            .Where(w => w.TeacherId != null)
            .Select(w => w.TeacherId!.Value)
            .Distinct()
            .ToListAsync();

        var workloadRows = await _db.Workloads
            .AsNoTracking()
            .Where(w => w.TeacherId != null &&
                        w.DisciplineId != null &&
                        w.SubgroupId == null &&
                        (w.GroupId == null || w.GroupId == group.Id) &&
                        (w.SemesterNumber == null ||
                         w.SemesterNumber == request.SemesterNumber))
            .Select(w => new
            {
                TeacherId = w.TeacherId!.Value,
                DisciplineId = w.DisciplineId!.Value
            })
            .ToListAsync();

        var teachersWithWorkload = teachersWithAnyWorkload.ToHashSet();

        var unboundTeacherIds = teacherIds
            .Where(id => !teachersWithWorkload.Contains(id))
            .ToList();

        var boundByDiscipline = workloadRows
            .GroupBy(w => w.DisciplineId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(w => w.TeacherId).Distinct().ToList());

        // Учитываем и допуск к специальностям: преподаватель с закреплёнными
        // специальностями не должен попадать в группы другой специальности.
        // Исключение — явное закрепление дисциплины в нагрузке: оно важнее
        // общего допуска по специальности.
        var specializationRows = await _db.TeacherSpecializations
            .AsNoTracking()
            .Select(ts => new { ts.TeacherId, ts.SpecializationId })
            .ToListAsync();

        var teachersWithSpecialization = specializationRows
            .Select(ts => ts.TeacherId)
            .ToHashSet();

        var teachersForGroupSpecialization = specializationRows
            .Where(ts => ts.SpecializationId == group.SpecializationId)
            .Select(ts => ts.TeacherId)
            .ToHashSet();

        var unboundTeachersForGroupSpecialization = unboundTeacherIds
            .Where(id => teachersForGroupSpecialization.Contains(id) ||
                         !teachersWithSpecialization.Contains(id))
            .ToList();

        var teachersByDiscipline = new Dictionary<int, IReadOnlyList<int>>();
        foreach (var disciplineId in demands.Select(d => d.DisciplineId).Distinct())
        {
            var explicitlyBound = boundByDiscipline.TryGetValue(disciplineId, out var bound)
                ? bound.AsEnumerable()
                : Enumerable.Empty<int>();

            teachersByDiscipline[disciplineId] = explicitlyBound
                .Concat(unboundTeachersForGroupSpecialization)
                .Distinct()
                .ToList();
        }

        var result = ScheduleGeneratorService.Generate(new ScheduleGeneratorInput(
            group.Id,
            request.SemesterNumber,
            demands,
            slots,
            teacherIds,
            cabinetIds,
            existing,
            teachersByDiscipline));

        var disciplineNames = items
            .GroupBy(i => i.DisciplineId)
            .ToDictionary(g => g.Key, g => g.First().Discipline?.NameDiscipline ?? string.Empty);

        var teachers = await _db.Users
            .AsNoTracking()
            .Where(u => u.Role != null && u.Role.NameRole == "Teacher")
            .ToListAsync();
        var teacherNames = teachers.ToDictionary(t => t.Id, FormatTeacherName);

        var cabinetNumbers = await _db.Cabinets
            .AsNoTracking()
            .ToDictionaryAsync(c => c.Id, c => c.NumCab);

        var lessonById = lessons.ToDictionary(l => l.Id);

        var generated = result.GeneratedLessons
            .OrderBy(e => e.DayOfWeek)
            .ThenBy(e => ParseLessonNumber(lessonById.GetValueOrDefault(e.LessonId)?.NumberLesson))
            .Select(e =>
            {
                var lesson = lessonById.GetValueOrDefault(e.LessonId);
                return new GeneratedLessonDto
                {
                    Date = weekStart.AddDays(e.DayOfWeek - FirstStudyDay),
                    DayOfWeek = e.DayOfWeek,
                    LessonId = e.LessonId,
                    LessonNumber = ParseLessonNumber(lesson?.NumberLesson),
                    TimeStart = lesson?.TimeStart.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty,
                    TimeEnd = lesson?.TimeEnd.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty,
                    DisciplineId = e.DisciplineId,
                    Discipline = disciplineNames.GetValueOrDefault(e.DisciplineId, string.Empty),
                    TeacherId = e.TeacherId,
                    Teacher = teacherNames.GetValueOrDefault(e.TeacherId, string.Empty),
                    CabinetId = e.CabinetId,
                    Cabinet = cabinetNumbers.GetValueOrDefault(e.CabinetId, string.Empty),
                    GroupId = group.Id,
                    GroupNumber = group.NumberGroup,
                    SemesterNumber = e.SemesterNumber
                };
            })
            .ToList();

        return Ok(new GenerateDraftResponse
        {
            GroupId = group.Id,
            GroupNumber = group.NumberGroup,
            SemesterNumber = request.SemesterNumber,
            HasPlan = true,
            CurriculumId = curriculum.Id,
            CurriculumName = curriculum.Name,
            WeekStart = FormatDate(weekStart),
            GeneratedLessons = generated,
            FailedLessons = result.FailedLessons.Select(f => new ScheduleGenerationFailureDto
            {
                DisciplineId = f.DisciplineId,
                Discipline = disciplineNames.GetValueOrDefault(f.DisciplineId, string.Empty),
                RequiredLessons = f.RequiredLessons,
                PlacedLessons = f.PlacedLessons,
                Reason = f.Reason
            }).ToList()
        });
    }

    [Authorize(Roles = "Methodologist,Admin")]
    [HttpPost("save-draft")]
    public async Task<IActionResult> SaveDraft([FromBody] SaveDraftRequest request)
    {
        if (request.Lessons is null || request.Lessons.Count == 0)
            return BadRequest(new { message = "Черновик пуст" });

        foreach (var lesson in request.Lessons)
        {
            var error = await ValidateRequestAsync(lesson);
            if (error is not null)
                return BadRequest(new { message = error });
        }

        var hoursError = await ValidateDraftHoursAsync(request.Lessons);
        if (hoursError is not null)
            return BadRequest(new { message = hoursError });

        var conflict = await FindDraftConflictsResponseAsync(request.Lessons);
        if (conflict is not null)
            return conflict;

        var entries = request.Lessons.Select(lesson => new ScheduleEntry
        {
            Date = lesson.Date,
            DayOfWeek = ToIsoDayOfWeek(lesson.Date),
            LessonId = lesson.LessonId,
            GroupId = lesson.GroupId,
            SubgroupId = lesson.SubgroupId,
            TeacherId = lesson.TeacherId,
            CabinetId = lesson.CabinetId,
            DisciplineId = lesson.DisciplineId,
            SemesterNumber = lesson.SemesterNumber,
            CreatedAt = DateTime.UtcNow
        }).ToList();

        _db.ScheduleEntries.AddRange(entries);

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Conflict(new ScheduleConflictResponse
            {
                Message = "Конфликт расписания",
                Conflicts = new List<ScheduleConflictDto>
                {
                    new()
                    {
                        Type = "group",
                        Message = "Один из слотов уже занят группой, преподавателем или аудиторией (в том числе в другом семестре). Обновите расписание и повторите попытку."
                    }
                }
            });
        }

        return StatusCode(StatusCodes.Status201Created, new
        {
            savedCount = entries.Count,
            ids = entries.Select(e => e.Id).ToList()
        });
    }

    // --- Редактирование расписания ---

    [Authorize(Roles = "Methodologist,Admin")]
    [HttpPost]
    public async Task<IActionResult> CreateEntry([FromBody] ScheduleEntryRequest request)
    {
        var error = await ValidateRequestAsync(request);
        if (error is not null)
            return BadRequest(new { message = error });

        var hoursError = await ValidateHoursAsync(request, null);
        if (hoursError is not null)
            return BadRequest(new { message = hoursError });

        var conflict = await FindConflictsResponseAsync(null, request);
        if (conflict is not null)
            return conflict;

        var entry = new ScheduleEntry
        {
            Date = request.Date,
            DayOfWeek = ToIsoDayOfWeek(request.Date),
            LessonId = request.LessonId,
            GroupId = request.GroupId,
            SubgroupId = request.SubgroupId,
            TeacherId = request.TeacherId,
            CabinetId = request.CabinetId,
            DisciplineId = request.DisciplineId,
            SemesterNumber = request.SemesterNumber,
            CreatedAt = DateTime.UtcNow
        };

        _db.ScheduleEntries.Add(entry);

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Conflict(new ScheduleConflictResponse
            {
                Message = "Конфликт расписания",
                Conflicts = new List<ScheduleConflictDto>
                {
                    new()
                    {
                        Type = "group",
                        Message = "В этом слоте у группы уже есть урок"
                    }
                }
            });
        }

        return StatusCode(StatusCodes.Status201Created, new { id = entry.Id });
    }

    [Authorize(Roles = "Methodologist,Admin")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> UpdateEntry(int id, [FromBody] ScheduleEntryRequest request)
    {
        var entry = await _db.ScheduleEntries.FirstOrDefaultAsync(e => e.Id == id);
        if (entry is null)
            return NotFound(new { message = "Урок не найден" });

        var error = await ValidateRequestAsync(request);
        if (error is not null)
            return BadRequest(new { message = error });

        var hoursError = await ValidateHoursAsync(request, id);
        if (hoursError is not null)
            return BadRequest(new { message = hoursError });

        var conflict = await FindConflictsResponseAsync(id, request);
        if (conflict is not null)
            return conflict;

        entry.Date = request.Date;
        entry.DayOfWeek = ToIsoDayOfWeek(request.Date);
        entry.LessonId = request.LessonId;
        entry.GroupId = request.GroupId;
        entry.SubgroupId = request.SubgroupId;
        entry.TeacherId = request.TeacherId;
        entry.CabinetId = request.CabinetId;
        entry.DisciplineId = request.DisciplineId;
        entry.SemesterNumber = request.SemesterNumber;
        entry.UpdatedAt = DateTime.UtcNow;

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Conflict(new ScheduleConflictResponse
            {
                Message = "Конфликт расписания",
                Conflicts = new List<ScheduleConflictDto>
                {
                    new()
                    {
                        Type = "group",
                        Message = "В этом слоте у группы уже есть урок"
                    }
                }
            });
        }

        return Ok(new { id = entry.Id });
    }

    [Authorize(Roles = "Methodologist,Admin")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteEntry(int id)
    {
        var entry = await _db.ScheduleEntries.FirstOrDefaultAsync(e => e.Id == id);
        if (entry is null)
            return NotFound(new { message = "Урок не найден" });

        _db.ScheduleEntries.Remove(entry);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    // --- Вспомогательные методы ---

    private async Task<string?> ValidateRequestAsync(ScheduleEntryRequest request)
    {
        if (request.Date == default)
            return "Не указана дата урока";

        if (request.SemesterNumber is < MinSemester or > MaxSemester)
            return "Некорректный номер семестра";

        var lesson = await _db.Lessons.AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == request.LessonId);
        if (lesson is null)
            return "Урок (звонок) не найден";

        var group = await _db.Groups.AsNoTracking()
            .Include(g => g.Specialization)
            .FirstOrDefaultAsync(g => g.Id == request.GroupId);
        if (group is null)
            return "Группа не найдена";

        var teacher = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == request.TeacherId);
        if (teacher is null)
            return "Преподаватель не найден";

        var cabinet = await _db.Cabinets.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == request.CabinetId);
        if (cabinet is null)
            return "Кабинет не найден";

        var discipline = await _db.Disciplines.AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == request.DisciplineId);
        if (discipline is null)
            return "Дисциплина не найдена";

        // Если для преподавателя настроена нагрузка, он может вести только
        // закреплённые за ним дисциплины. Без нагрузки ограничение не
        // применяется — так старые данные и черновики остаются рабочими.
        var teacherWorkloads = await _db.Workloads.AsNoTracking()
            .Where(w => w.TeacherId == request.TeacherId && w.DisciplineId != null)
            .Select(w => new
            {
                DisciplineId = w.DisciplineId!.Value,
                w.TypeLessonsId,
                w.SubgroupId,
                w.GroupId,
                w.SemesterNumber
            })
            .ToListAsync();

        var workloadDisciplineIds = teacherWorkloads
            .Select(w => w.DisciplineId)
            .Distinct()
            .ToList();

        if (workloadDisciplineIds.Count > 0 &&
            !workloadDisciplineIds.Contains(request.DisciplineId))
        {
            return $"Преподаватель не закреплён за дисциплиной «{discipline.NameDiscipline}». " +
                   "Выберите другого преподавателя или добавьте дисциплину в нагрузку.";
        }

        // M14/M15: если дисциплина закреплена по видам занятий, проверяем точное
        // соответствие: подгруппа — практика этой подгруппы, вся группа —
        // теория или практика всей группы. Учитываем группу и семестр урока:
        // строки без семестра/группы (старые) действуют на все семестры и
        // группы. Старые строки без вида занятия по-прежнему разрешают любые
        // занятия дисциплины.
        var disciplineWorkloads = teacherWorkloads
            .Where(w => w.DisciplineId == request.DisciplineId)
            .ToList();
        var typedForLesson = disciplineWorkloads
            .Where(w => WorkloadLessonTypes.IsTypedId(w.TypeLessonsId) &&
                        (w.GroupId == null || w.GroupId == request.GroupId) &&
                        (w.SemesterNumber == null ||
                         w.SemesterNumber == request.SemesterNumber))
            .ToList();
        var hasLegacyForLesson = disciplineWorkloads.Any(w =>
            !WorkloadLessonTypes.IsTypedId(w.TypeLessonsId) &&
            (w.GroupId == null || w.GroupId == request.GroupId) &&
            (w.SemesterNumber == null ||
             w.SemesterNumber == request.SemesterNumber));
        var hasTypedBinding = disciplineWorkloads.Any(w =>
            WorkloadLessonTypes.IsTypedId(w.TypeLessonsId));

        if (typedForLesson.Count > 0)
        {
            var matchesTypedBinding = request.SubgroupId.HasValue
                ? typedForLesson.Any(w =>
                    w.TypeLessonsId == WorkloadLessonTypes.PracticeId &&
                    w.SubgroupId == request.SubgroupId.Value)
                : typedForLesson.Any(w =>
                    w.SubgroupId == null &&
                    (w.TypeLessonsId == WorkloadLessonTypes.TheoryId ||
                     w.TypeLessonsId == WorkloadLessonTypes.PracticeId));

            if (!matchesTypedBinding)
            {
                return request.SubgroupId.HasValue
                    ? "Преподаватель не закреплён в нагрузке за практикой этой подгруппы. " +
                      "Выберите другого преподавателя или измените нагрузку."
                    : "Преподаватель не закреплён в нагрузке за занятиями всей группы (теорией). " +
                      "Выберите другого преподавателя или измените нагрузку.";
            }
        }
        else if (!hasLegacyForLesson && hasTypedBinding)
        {
            return $"Преподаватель не закреплён в нагрузке за дисциплиной «{discipline.NameDiscipline}» " +
                   $"в семестре {request.SemesterNumber} для этой группы. " +
                   "Выберите другого преподавателя или измените нагрузку.";
        }

        // Если за преподавателем закреплены специальности, он может вести
        // занятия только у групп этих специальностей. Явное закрепление
        // дисциплины в нагрузке важнее общего допуска по специальности.
        var isBoundToDiscipline = workloadDisciplineIds.Contains(request.DisciplineId);
        var teacherSpecializationIds = await _db.TeacherSpecializations.AsNoTracking()
            .Where(ts => ts.TeacherId == request.TeacherId)
            .Select(ts => ts.SpecializationId)
            .Distinct()
            .ToListAsync();

        if (!isBoundToDiscipline &&
            teacherSpecializationIds.Count > 0 &&
            !teacherSpecializationIds.Contains(group.SpecializationId))
        {
            var code = group.Specialization?.CodeSpecialization ?? "выбранной";
            return $"Преподаватель не закреплён за специальностью «{code}». " +
                   "Выберите другого преподавателя или добавьте специальность " +
                   "в закрепления преподавателя.";
        }

        if (request.SubgroupId.HasValue)
        {
            var subgroup = await _db.Subgroups.AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == request.SubgroupId.Value);
            if (subgroup is null)
                return "Подгруппа не найдена";
            if (subgroup.GroupId != request.GroupId)
                return "Подгруппа относится к другой группе";
        }

        if (lesson.CorpusId != group.CorpusId)
            return "Звонок относится к другому корпусу";
        // Кабинеты, созданные до M2, могут не иметь корпуса.
        if (cabinet.CorpusId.HasValue && cabinet.CorpusId.Value != group.CorpusId)
            return "Кабинет относится к другому корпусу";

        return null;
    }

    /// <summary>
    /// Проверяет лимит часов учебного плана для группы, дисциплины и семестра.
    /// Если учебного плана для специальности и года набора нет, ограничение
    /// не применяется — так сохраняется совместимость со старыми данными.
    /// </summary>
    private async Task<string?> ValidateHoursAsync(ScheduleEntryRequest request, int? currentEntryId)
    {
        var group = await _db.Groups.AsNoTracking()
            .FirstOrDefaultAsync(g => g.Id == request.GroupId);
        if (group is null)
            return "Группа не найдена";

        var plan = await GetPlannedHoursAsync(group, request.DisciplineId, request.SemesterNumber);
        if (plan.Curriculum is null)
            return null;

        if (!plan.DisciplineInPlan)
            return "Дисциплина не входит в учебный план группы";

        var scheduledLessons = await CountScheduledLessonsAsync(
            request.GroupId, request.DisciplineId, request.SemesterNumber, currentEntryId);

        return CurriculumValidationService.ExceedsLimit(plan.PlannedHours, scheduledLessons)
            ? HoursLimitMessage
            : null;
    }

    private async Task<Curriculum?> FindGroupCurriculumAsync(Group group) =>
        await _db.Curricula
            .AsNoTracking()
            .Where(c => c.SpecializationId == group.SpecializationId &&
                        c.Year == group.YearAdmission.Year)
            // У специальности и года может быть несколько планов: пустой
            // черновик не должен перекрывать заполненный план, иначе у группы
            // внезапно «пропадают» все дисциплины.
            .OrderByDescending(c => c.Items.Count)
            .ThenByDescending(c => c.Id)
            .FirstOrDefaultAsync();

    /// <summary>
    /// Возвращает учебный план группы и часы дисциплины в семестре.
    /// </summary>
    private async Task<PlannedHoursInfo> GetPlannedHoursAsync(
        Group group,
        int disciplineId,
        int semester)
    {
        var curriculum = await FindGroupCurriculumAsync(group);
        if (curriculum is null)
            return new PlannedHoursInfo(null, false, 0);

        var item = await _db.CurriculumItems
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.CurriculumId == curriculum.Id &&
                                      i.DisciplineId == disciplineId);

        if (item is null)
            return new PlannedHoursInfo(curriculum, false, 0);

        var planned = await _db.SemesterLoads
            .AsNoTracking()
            .Where(load => load.CurriculumItemId == item.Id &&
                           load.SemesterNumber == semester)
            .SumAsync(load => (int?)load.Hours) ?? 0;

        return new PlannedHoursInfo(curriculum, true, planned, item.IsSubgrouped);
    }

    /// <summary>
    /// Проверяет лимиты часов для всего черновика сразу: учитывает и уже
    /// сохранённые уроки, и более ранние уроки из этого же пакета.
    /// </summary>
    private async Task<string?> ValidateDraftHoursAsync(
        IReadOnlyList<ScheduleEntryRequest> lessons)
    {
        var groupIds = lessons.Select(l => l.GroupId).Distinct().ToList();
        var semesters = lessons.Select(l => l.SemesterNumber).Distinct().ToList();

        var groups = await _db.Groups
            .AsNoTracking()
            .Where(g => groupIds.Contains(g.Id))
            .ToDictionaryAsync(g => g.Id);

        var disciplineNames = await _db.Disciplines
            .AsNoTracking()
            .ToDictionaryAsync(d => d.Id, d => d.NameDiscipline);

        var scheduled = await _db.ScheduleEntries
            .AsNoTracking()
            .Where(e => semesters.Contains(e.SemesterNumber))
            .Select(e => new { e.GroupId, e.DisciplineId, e.SemesterNumber })
            .ToListAsync();

        var counts = scheduled
            .GroupBy(e => (e.GroupId, e.DisciplineId, e.SemesterNumber))
            .ToDictionary(g => g.Key, g => g.Count());

        var plans = new Dictionary<(int GroupId, int DisciplineId, int Semester), PlannedHoursInfo>();

        foreach (var lesson in lessons)
        {
            if (!groups.TryGetValue(lesson.GroupId, out var group))
                return "Группа не найдена";

            var key = (lesson.GroupId, lesson.DisciplineId, lesson.SemesterNumber);

            if (!plans.TryGetValue(key, out var plan))
            {
                plan = await GetPlannedHoursAsync(
                    group, lesson.DisciplineId, lesson.SemesterNumber);
                plans[key] = plan;
            }

            // Без учебного плана ограничение не применяется.
            if (plan.Curriculum is null)
                continue;

            if (!plan.DisciplineInPlan)
                return "Дисциплина не входит в учебный план группы";

            var used = counts.GetValueOrDefault(key);

            if (CurriculumValidationService.ExceedsLimit(plan.PlannedHours, used))
                return HoursLimitMessage;

            counts[key] = used + 1;
        }

        return null;
    }

    /// <summary>
    /// Финальная проверка черновика через <see cref="ScheduleConflictChecker"/>.
    /// Уроки пакета проверяются и между собой, и с уже сохранённым расписанием.
    /// </summary>
    private async Task<IActionResult?> FindDraftConflictsResponseAsync(
        IReadOnlyList<ScheduleEntryRequest> lessons)
    {
        var dates = lessons.Select(l => l.Date).Distinct().ToList();

        var existing = await _db.ScheduleEntries
            .AsNoTracking()
            .Include(e => e.Group)
            .Include(e => e.Subgroup)
            .Include(e => e.Teacher)
            .Include(e => e.Cabinet)
            .Where(e => dates.Contains(e.Date))
            .ToListAsync();

        var groupNumbers = await _db.Groups
            .AsNoTracking()
            .ToDictionaryAsync(g => g.Id, g => g.NumberGroup);

        var cabinetNumbers = await _db.Cabinets
            .AsNoTracking()
            .ToDictionaryAsync(c => c.Id, c => c.NumCab);

        var teachers = await _db.Users
            .AsNoTracking()
            .Where(u => u.Role != null && u.Role.NameRole == "Teacher")
            .ToListAsync();
        var teacherNames = teachers.ToDictionary(t => t.Id, FormatTeacherName);

        var accepted = new List<ScheduleEntry>();

        for (var index = 0; index < lessons.Count; index++)
        {
            var lesson = lessons[index];

            var relevant = existing
                .Where(e => e.Date == lesson.Date)
                .Concat(accepted.Where(e => e.Date == lesson.Date));

            var conflicts = ScheduleConflictChecker.FindConflicts(
                null,
                lesson.Date,
                lesson.LessonId,
                lesson.GroupId,
                lesson.TeacherId,
                lesson.CabinetId,
                lesson.SubgroupId,
                relevant);

            if (conflicts.Count > 0)
            {
                var entriesById = existing.ToDictionary(e => e.Id);
                foreach (var entry in accepted)
                    entriesById[entry.Id] = entry;

                var details = conflicts.Select(conflict =>
                {
                    var other = entriesById[conflict.EntryId];

                    var groupNumber = other.Group?.NumberGroup
                                      ?? groupNumbers.GetValueOrDefault(other.GroupId);
                    var teacherName = FormatTeacherName(other.Teacher);
                    if (string.IsNullOrWhiteSpace(teacherName))
                        teacherName = teacherNames.GetValueOrDefault(other.TeacherId);
                    var cabinetNumber = other.Cabinet?.NumCab
                                        ?? cabinetNumbers.GetValueOrDefault(other.CabinetId);

                    var message = conflict.Type switch
                    {
                        ScheduleConflictType.Group =>
                            $"Группа {groupNumber} уже занята в это время",
                        ScheduleConflictType.Teacher =>
                            $"Преподаватель {teacherName} уже занят в это время",
                        ScheduleConflictType.Cabinet =>
                            $"Кабинет {cabinetNumber} уже занят в это время",
                        _ => "Конфликт расписания"
                    };

                    return new ScheduleConflictDto
                    {
                        Type = conflict.Type.ToString().ToLowerInvariant(),
                        EntryId = conflict.EntryId,
                        Message = message
                    };
                }).ToList();

                return Conflict(new ScheduleConflictResponse
                {
                    Message = "Конфликт расписания",
                    Conflicts = details
                });
            }

            // Отрицательные идентификаторы позволяют отличить уроки пакета
            // от сохранённых записей в сообщениях о конфликтах.
            accepted.Add(new ScheduleEntry
            {
                Id = -(index + 1),
                Date = lesson.Date,
                DayOfWeek = ToIsoDayOfWeek(lesson.Date),
                LessonId = lesson.LessonId,
                GroupId = lesson.GroupId,
                SubgroupId = lesson.SubgroupId,
                TeacherId = lesson.TeacherId,
                CabinetId = lesson.CabinetId,
                DisciplineId = lesson.DisciplineId,
                SemesterNumber = lesson.SemesterNumber
            });
        }

        return null;
    }

    private Task<int> CountScheduledLessonsAsync(
        int groupId,
        int disciplineId,
        int semester,
        int? excludedEntryId) =>
        _db.ScheduleEntries
            .AsNoTracking()
            .CountAsync(e => e.GroupId == groupId &&
                             e.DisciplineId == disciplineId &&
                             e.SemesterNumber == semester &&
                             (!excludedEntryId.HasValue || e.Id != excludedEntryId.Value));

    private sealed record PlannedHoursInfo(
        Curriculum? Curriculum,
        bool DisciplineInPlan,
        int PlannedHours,
        bool IsSubgrouped = false);

    private async Task<IActionResult?> FindConflictsResponseAsync(int? currentEntryId, ScheduleEntryRequest request)
    {
        var existing = await _db.ScheduleEntries
            .AsNoTracking()
            .Include(e => e.Group)
            .Include(e => e.Subgroup)
            .Include(e => e.Teacher)
            .Include(e => e.Cabinet)
            .Where(e => e.Date == request.Date &&
                        e.LessonId == request.LessonId &&
                        (!currentEntryId.HasValue || e.Id != currentEntryId.Value))
            .ToListAsync();

        var conflicts = ScheduleConflictChecker.FindConflicts(
            currentEntryId,
            request.Date,
            request.LessonId,
            request.GroupId,
            request.TeacherId,
            request.CabinetId,
            request.SubgroupId,
            existing);

        if (conflicts.Count == 0)
            return null;

        var entriesById = existing.ToDictionary(e => e.Id);

        var details = conflicts.Select(c =>
        {
            var other = entriesById[c.EntryId];
            var message = c.Type switch
            {
                ScheduleConflictType.Group =>
                    $"Группа {other.Group?.NumberGroup} уже занята в это время",
                ScheduleConflictType.Teacher =>
                    $"Преподаватель {FormatTeacherName(other.Teacher)} уже занят в это время",
                ScheduleConflictType.Cabinet =>
                    $"Кабинет {other.Cabinet?.NumCab} уже занят в это время",
                _ => "Конфликт расписания"
            };

            return new ScheduleConflictDto
            {
                Type = c.Type.ToString().ToLowerInvariant(),
                EntryId = c.EntryId,
                Message = message
            };
        }).ToList();

        return Conflict(new ScheduleConflictResponse
        {
            Message = "Конфликт расписания",
            Conflicts = details
        });
    }

    private async Task<TeacherScheduleDto> BuildTeacherScheduleAsync(
        User teacher,
        DateOnly? date,
        int? semester)
    {
        var weekStart = GetWeekStart(date ?? DateOnly.FromDateTime(DateTime.UtcNow));
        var weekEnd = GetWeekEnd(weekStart);

        var entries = await _db.ScheduleEntries
            .AsNoTracking()
            .Include(e => e.Lesson)
            .Include(e => e.Group)
            .Include(e => e.Subgroup)
            .Include(e => e.Teacher)
            .Include(e => e.Cabinet).ThenInclude(c => c!.Corpus)
            .Include(e => e.Discipline)
            .Where(e => e.TeacherId == teacher.Id &&
                        e.Date >= weekStart &&
                        e.Date <= weekEnd &&
                        (!semester.HasValue || e.SemesterNumber == semester.Value))
            .OrderBy(e => e.Date)
            .ThenBy(e => e.Lesson!.NumberLesson)
            .ToListAsync();

        var lessons = entries
            .Select(e => e.Lesson!)
            .GroupBy(l => l.Id)
            .Select(g => g.First())
            .OrderBy(l => l.NumberLesson)
            .Select(MapLesson)
            .ToList();

        var disciplines = entries
            .Select(e => e.Discipline?.NameDiscipline ?? string.Empty)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct()
            .OrderBy(name => name)
            .ToList();

        return new TeacherScheduleDto
        {
            TeacherId = teacher.Id,
            TeacherName = FormatTeacherName(teacher),
            TeacherFullName = FormatTeacherFullName(teacher),
            Disciplines = disciplines,
            SemesterNumber = semester ?? 0,
            WeekStart = FormatDate(weekStart),
            Lessons = lessons,
            Days = BuildDays(entries, weekStart)
        };
    }

    private static List<ScheduleDayDto> BuildDays(IEnumerable<ScheduleEntry> entries, DateOnly weekStart)
    {
        var byDate = entries
            .GroupBy(e => e.Date)
            .ToDictionary(g => g.Key, g => g.OrderBy(e => e.Lesson!.NumberLesson)
                                            .Select(MapEntry)
                                            .ToList());

        var days = new List<ScheduleDayDto>();
        for (var offset = 0; offset <= LastStudyDay - FirstStudyDay; offset++)
        {
            var date = weekStart.AddDays(offset);
            days.Add(new ScheduleDayDto
            {
                DayOfWeek = ToIsoDayOfWeek(date),
                Date = FormatDate(date),
                Entries = byDate.GetValueOrDefault(date) ?? new List<ScheduleEntryDto>()
            });
        }

        return days;
    }

    private static ScheduleLessonDto MapLesson(Lesson lesson) => new()
    {
        Id = lesson.Id,
        Number = ParseLessonNumber(lesson.NumberLesson),
        TimeStart = lesson.TimeStart.ToString("HH:mm", CultureInfo.InvariantCulture),
        TimeEnd = lesson.TimeEnd.ToString("HH:mm", CultureInfo.InvariantCulture)
    };

    private static ScheduleEntryDto MapEntry(ScheduleEntry entry) => new()
    {
        Id = entry.Id,
        Date = FormatDate(entry.Date),
        DayOfWeek = entry.DayOfWeek,
        LessonId = entry.LessonId,
        LessonNumber = ParseLessonNumber(entry.Lesson?.NumberLesson),
        TimeStart = entry.Lesson?.TimeStart.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty,
        TimeEnd = entry.Lesson?.TimeEnd.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty,
        DisciplineId = entry.DisciplineId,
        Discipline = entry.Discipline?.NameDiscipline ?? string.Empty,
        TeacherId = entry.TeacherId,
        Teacher = FormatTeacherName(entry.Teacher),
        CabinetId = entry.CabinetId,
        Cabinet = entry.Cabinet?.NumCab ?? string.Empty,
        GroupId = entry.GroupId,
        GroupNumber = entry.Group?.NumberGroup ?? string.Empty,
        SubgroupId = entry.SubgroupId,
        SubgroupNumber = entry.Subgroup?.NumberSubgroup ?? string.Empty,
        CorpusName = entry.Cabinet?.Corpus?.NameCorpus ?? entry.Group?.Corpus?.NameCorpus ?? string.Empty,
        SemesterNumber = entry.SemesterNumber,
        IsReplacement = false
    };

    private static int ParseLessonNumber(string? number) =>
        int.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result)
            ? result
            : 0;

    private static DateOnly GetWeekStart(DateOnly date)
    {
        var offset = ((int)date.DayOfWeek + 6) % 7; // понедельник = 0
        return date.AddDays(-offset);
    }

    private static DateOnly GetWeekEnd(DateOnly weekStart) =>
        weekStart.AddDays(LastStudyDay - FirstStudyDay);

    private static int ToIsoDayOfWeek(DateOnly date) => ((int)date.DayOfWeek + 6) % 7 + 1;

    private static string FormatDate(DateOnly date) =>
        date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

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

    private static string FormatTeacherFullName(User user)
    {
        // Сначала фамилия, затем имя и отчество.
        var name = string.Join(" ", new[] { user.LastName, user.FirstName, user.Patronymic }
            .Where(part => !string.IsNullOrWhiteSpace(part)));

        return string.IsNullOrWhiteSpace(name) ? user.Login : name;
    }
}
