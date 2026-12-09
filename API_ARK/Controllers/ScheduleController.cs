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

        var lessons = await _db.Lessons
            .AsNoTracking()
            .Where(l => l.CorpusId == group.CorpusId)
            .OrderBy(l => l.NumberLesson)
            .ToListAsync();

        var entries = await _db.ScheduleEntries
            .AsNoTracking()
            .Include(e => e.Lesson)
            .Include(e => e.Group)
            .Include(e => e.Teacher)
            .Include(e => e.Cabinet).ThenInclude(c => c!.Corpus)
            .Include(e => e.Discipline)
            .Where(e => e.GroupId == groupId &&
                        e.DayOfWeek >= FirstStudyDay &&
                        e.DayOfWeek <= LastStudyDay &&
                        (!semester.HasValue || e.SemesterNumber == semester.Value))
            .OrderBy(e => e.DayOfWeek)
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

        // В расписание периода попадают только группы этого учебного года.
        var academicYear = AcademicYear.StartYear(day);

        var groups = await _db.Groups
            .AsNoTracking()
            .Include(g => g.Course)
            .Include(g => g.Specialization)
            .Where(g => g.CorpusId == corpusId && g.YearAdmission.Year == academicYear)
            .OrderBy(g => g.NumberGroup)
            .ToListAsync();

        var groupIds = groups.Select(g => g.Id).ToList();

        var entries = await _db.ScheduleEntries
            .AsNoTracking()
            .Include(e => e.Lesson)
            .Include(e => e.Group)
            .Include(e => e.Teacher)
            .Include(e => e.Cabinet).ThenInclude(c => c!.Corpus)
            .Include(e => e.Discipline)
            .Where(e => groupIds.Contains(e.GroupId) &&
                        e.DayOfWeek == dayOfWeek &&
                        (!semester.HasValue || e.SemesterNumber == semester.Value))
            .OrderBy(e => e.Lesson!.NumberLesson)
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
                ShortName = g.Specialization?.ShortName ?? string.Empty,
                YearAdmission = g.YearAdmission,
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

        var existing = await _db.ScheduleEntries
            .AsNoTracking()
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

        var result = ScheduleGeneratorService.Generate(new ScheduleGeneratorInput(
            group.Id,
            request.SemesterNumber,
            demands,
            slots,
            teacherIds,
            cabinetIds,
            existing));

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

        var (hoursError, hoursWarnings) = await ValidateDraftHoursAsync(request.Lessons);
        if (hoursError is not null)
            return BadRequest(new { message = hoursError });

        var conflict = await FindDraftConflictsResponseAsync(request.Lessons);
        if (conflict is not null)
            return conflict;

        var entries = request.Lessons.Select(lesson => new ScheduleEntry
        {
            DayOfWeek = lesson.DayOfWeek,
            LessonId = lesson.LessonId,
            GroupId = lesson.GroupId,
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
            ids = entries.Select(e => e.Id).ToList(),
            warnings = hoursWarnings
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

        var hoursWarning = await GetHoursWarningAsync(request, null);

        var conflict = await FindConflictsResponseAsync(null, request);
        if (conflict is not null)
            return conflict;

        var entry = new ScheduleEntry
        {
            DayOfWeek = request.DayOfWeek,
            LessonId = request.LessonId,
            GroupId = request.GroupId,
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

        return StatusCode(StatusCodes.Status201Created, new
        {
            id = entry.Id,
            warnings = ToWarnings(hoursWarning)
        });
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

        var hoursWarning = await GetHoursWarningAsync(request, id);

        var conflict = await FindConflictsResponseAsync(id, request);
        if (conflict is not null)
            return conflict;

        entry.DayOfWeek = request.DayOfWeek;
        entry.LessonId = request.LessonId;
        entry.GroupId = request.GroupId;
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

        return Ok(new
        {
            id = entry.Id,
            warnings = ToWarnings(hoursWarning)
        });
    }

    // --- Вспомогательные методы ---

    private async Task<string?> ValidateRequestAsync(ScheduleEntryRequest request)
    {
        if (request.DayOfWeek is < FirstStudyDay or > 7)
            return "Некорректный день недели";

        if (request.SemesterNumber is < MinSemester or > MaxSemester)
            return "Некорректный номер семестра";

        var lesson = await _db.Lessons.AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == request.LessonId);
        if (lesson is null)
            return "Урок (звонок) не найден";

        var group = await _db.Groups.AsNoTracking()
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

        if (lesson.CorpusId != group.CorpusId)
            return "Звонок относится к другому корпусу";

        // Кабинеты, созданные до M2, могут не иметь корпуса.
        if (cabinet.CorpusId.HasValue && cabinet.CorpusId.Value != group.CorpusId)
            return "Кабинет относится к другому корпусу";

        return null;
    }

    /// <summary>
    /// Возвращает предупреждение, если урок выводит часы группы по дисциплине
    /// за лимит учебного плана. Сохранение при этом не блокируется.
    /// Если учебного плана для специальности и года набора нет, ограничение
    /// не применяется — так сохраняется совместимость со старыми данными.
    /// </summary>
    private async Task<string?> GetHoursWarningAsync(
        ScheduleEntryRequest request,
        int? currentEntryId)
    {
        var group = await _db.Groups.AsNoTracking()
            .FirstOrDefaultAsync(g => g.Id == request.GroupId);
        if (group is null)
            return null;

        var plan = await GetPlannedHoursAsync(group, request.DisciplineId, request.SemesterNumber);
        if (plan.Curriculum is null || !plan.DisciplineInPlan)
            return null;

        var scheduledLessons = await CountScheduledLessonsAsync(
            request.GroupId, request.DisciplineId, request.SemesterNumber, currentEntryId);

        if (!CurriculumValidationService.ExceedsLimit(plan.PlannedHours, scheduledLessons))
            return null;

        var disciplineName = await _db.Disciplines.AsNoTracking()
            .Where(d => d.Id == request.DisciplineId)
            .Select(d => d.NameDiscipline)
            .FirstOrDefaultAsync() ?? string.Empty;

        return BuildHoursWarning(
            group.NumberGroup,
            disciplineName,
            plan.PlannedHours,
            CurriculumValidationService.CalculateScheduledHours(scheduledLessons + 1));
    }

    private static string BuildHoursWarning(
        string groupNumber,
        string disciplineName,
        int plannedHours,
        int scheduledHours)
    {
        var discipline = string.IsNullOrWhiteSpace(disciplineName)
            ? string.Empty
            : $" по дисциплине «{disciplineName}»";

        return $"У группы {groupNumber}{discipline} общее количество часов " +
               $"превысило {plannedHours} ч: в расписании {scheduledHours} ч.";
    }

    private static List<string> ToWarnings(string? warning) =>
        string.IsNullOrWhiteSpace(warning)
            ? new List<string>()
            : new List<string> { warning };

    private async Task<Curriculum?> FindGroupCurriculumAsync(Group group) =>
        await _db.Curricula
            .AsNoTracking()
            .Where(c => c.SpecializationId == group.SpecializationId &&
                        c.Year == group.YearAdmission.Year)
            .OrderByDescending(c => c.Id)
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

        return new PlannedHoursInfo(curriculum, true, planned);
    }

    /// <summary>
    /// Собирает предупреждения о превышении часов для всего черновика сразу:
    /// учитывает и уже сохранённые уроки, и более ранние уроки из этого же
    /// пакета. Сохранение при этом не блокируется.
    /// </summary>
    private async Task<(string? Error, List<string> Warnings)> ValidateDraftHoursAsync(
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
        var warnings = new List<string>();
        var warned = new HashSet<(int GroupId, int DisciplineId, int Semester)>();

        foreach (var lesson in lessons)
        {
            if (!groups.TryGetValue(lesson.GroupId, out var group))
                return ("Группа не найдена", warnings);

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
                return ("Дисциплина не входит в учебный план группы", warnings);

            var used = counts.GetValueOrDefault(key);

            if (CurriculumValidationService.ExceedsLimit(plan.PlannedHours, used) &&
                warned.Add(key))
            {
                warnings.Add(BuildHoursWarning(
                    group.NumberGroup,
                    disciplineNames.GetValueOrDefault(lesson.DisciplineId, string.Empty),
                    plan.PlannedHours,
                    CurriculumValidationService.CalculateScheduledHours(used + 1)));
            }

            counts[key] = used + 1;
        }

        return (null, warnings);
    }

    /// <summary>
    /// Финальная проверка черновика через <see cref="ScheduleConflictChecker"/>.
    /// Уроки пакета проверяются и между собой, и с уже сохранённым расписанием.
    /// </summary>
    private async Task<IActionResult?> FindDraftConflictsResponseAsync(
        IReadOnlyList<ScheduleEntryRequest> lessons)
    {
        var semesters = lessons.Select(l => l.SemesterNumber).Distinct().ToList();

        var existing = await _db.ScheduleEntries
            .AsNoTracking()
            .Include(e => e.Group)
            .Include(e => e.Teacher)
            .Include(e => e.Cabinet)
            .Where(e => semesters.Contains(e.SemesterNumber))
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
                .Where(e => e.SemesterNumber == lesson.SemesterNumber)
                .Concat(accepted.Where(e => e.SemesterNumber == lesson.SemesterNumber));

            var conflicts = ScheduleConflictChecker.FindConflicts(
                null,
                lesson.DayOfWeek,
                lesson.LessonId,
                lesson.GroupId,
                lesson.TeacherId,
                lesson.CabinetId,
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
                DayOfWeek = lesson.DayOfWeek,
                LessonId = lesson.LessonId,
                GroupId = lesson.GroupId,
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
        int PlannedHours);

    private async Task<IActionResult?> FindConflictsResponseAsync(int? currentEntryId, ScheduleEntryRequest request)
    {
        var existing = await _db.ScheduleEntries
            .AsNoTracking()
            .Include(e => e.Group)
            .Include(e => e.Teacher)
            .Include(e => e.Cabinet)
            .Where(e => e.DayOfWeek == request.DayOfWeek &&
                        e.LessonId == request.LessonId &&
                        e.SemesterNumber == request.SemesterNumber &&
                        (!currentEntryId.HasValue || e.Id != currentEntryId.Value))
            .ToListAsync();

        var conflicts = ScheduleConflictChecker.FindConflicts(
            currentEntryId,
            request.DayOfWeek,
            request.LessonId,
            request.GroupId,
            request.TeacherId,
            request.CabinetId,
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

        var entries = await _db.ScheduleEntries
            .AsNoTracking()
            .Include(e => e.Lesson)
            .Include(e => e.Group)
            .Include(e => e.Teacher)
            .Include(e => e.Cabinet).ThenInclude(c => c!.Corpus)
            .Include(e => e.Discipline)
            .Where(e => e.TeacherId == teacher.Id &&
                        e.DayOfWeek >= FirstStudyDay &&
                        e.DayOfWeek <= LastStudyDay &&
                        (!semester.HasValue || e.SemesterNumber == semester.Value))
            .OrderBy(e => e.DayOfWeek)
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
        var byDay = entries
            .GroupBy(e => e.DayOfWeek)
            .ToDictionary(g => g.Key, g => g.OrderBy(e => e.Lesson!.NumberLesson)
                                            .Select(MapEntry)
                                            .ToList());

        var days = new List<ScheduleDayDto>();
        for (var day = FirstStudyDay; day <= LastStudyDay; day++)
        {
            days.Add(new ScheduleDayDto
            {
                DayOfWeek = day,
                Date = FormatDate(weekStart.AddDays(day - FirstStudyDay)),
                Entries = byDay.GetValueOrDefault(day) ?? new List<ScheduleEntryDto>()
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

        var name = $"{initials} {user.LastName}".Trim();
        return string.IsNullOrWhiteSpace(name) ? user.Login : name;
    }

    private static string FormatTeacherFullName(User user)
    {
        var name = string.Join(" ", new[] { user.FirstName, user.Patronymic, user.LastName }
            .Where(part => !string.IsNullOrWhiteSpace(part)));

        return string.IsNullOrWhiteSpace(name) ? user.Login : name;
    }
}
