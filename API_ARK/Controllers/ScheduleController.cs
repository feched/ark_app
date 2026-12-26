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
            .Include(e => e.ReplacementTeacher)
            .Include(e => e.Cabinet).ThenInclude(c => c!.Corpus)
            .Include(e => e.Discipline)
            .Where(e => e.GroupId == groupId &&
                        e.Date >= weekStart &&
                        e.Date <= weekEnd &&
                        (!semester.HasValue || e.SemesterNumber == semester.Value))
            .OrderBy(e => e.Date)
            .ThenBy(e => e.Lesson!.NumberLesson)
            .ToListAsync();

        var specialEntries = await _db.ScheduleSpecialEntries
            .AsNoTracking()
            .Include(s => s.Lesson)
            .Include(s => s.Group).ThenInclude(g => g!.Corpus)
            .Include(s => s.Cabinet).ThenInclude(c => c!.Corpus)
            .Include(s => s.Teacher)
            .Include(s => s.Discipline)
            .Include(s => s.Assistants).ThenInclude(a => a.Teacher)
            .Where(s => s.GroupId == groupId &&
                        s.Date >= weekStart &&
                        s.Date <= weekEnd &&
                        (!semester.HasValue || s.SemesterNumber == semester.Value))
            .OrderBy(s => s.Date)
            .ThenBy(s => s.Lesson!.NumberLesson)
            .ToListAsync();

        var dayEntries = entries.Select(MapEntry)
            .Concat(specialEntries.Select(MapSpecialEntry))
            .ToList();

        return Ok(new GroupScheduleDto
        {
            GroupId = group.Id,
            GroupNumber = group.NumberGroup,
            CorpusId = group.CorpusId,
            WeekStart = FormatDate(weekStart),
            Lessons = lessons.Select(MapLesson).ToList(),
            Days = BuildDays(dayEntries, weekStart)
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
            .Include(e => e.ReplacementTeacher)
            .Include(e => e.Cabinet).ThenInclude(c => c!.Corpus)
            .Include(e => e.Discipline)
            .Where(e => groupIds.Contains(e.GroupId) &&
                        e.Date == day &&
                        (!semester.HasValue || e.SemesterNumber == semester.Value))
            .OrderBy(e => e.Date)
            .ThenBy(e => e.Lesson!.NumberLesson)
            .ToListAsync();

        var specialEntries = await _db.ScheduleSpecialEntries
            .AsNoTracking()
            .Include(s => s.Lesson)
            .Include(s => s.Group)
            .Include(s => s.Cabinet).ThenInclude(c => c!.Corpus)
            .Include(s => s.Teacher)
            .Include(s => s.Discipline)
            .Include(s => s.Assistants).ThenInclude(a => a.Teacher)
            .Where(s => groupIds.Contains(s.GroupId) &&
                        s.Date == day &&
                        (!semester.HasValue || s.SemesterNumber == semester.Value))
            .OrderBy(s => s.Lesson!.NumberLesson)
            .ToListAsync();

        var entriesByGroup = entries.Select(MapEntry)
            .Concat(specialEntries.Select(MapSpecialEntry))
            .GroupBy(e => e.GroupId)
            .ToDictionary(
                g => g.Key,
                g => g.OrderBy(e => e.LessonNumber)
                      .ThenBy(e => e.Id)
                      .ToList());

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

        var discipline = await _db.Disciplines.AsNoTracking()
            .Where(d => d.Id == disciplineId)
            .Select(d => new { d.IsRv })
            .FirstOrDefaultAsync();
        if (discipline is null)
            return NotFound(new { message = "Дисциплина не найдена" });

        var plan = await GetPlannedHoursAsync(group, disciplineId, semester);
        var lessonsScheduled = await CountScheduledLessonsAsync(
            groupId, disciplineId, semester, null);
        var scheduledHours = CurriculumValidationService.CalculateScheduledHours(lessonsScheduled);

        // M17: «Разговоры о важном» не входят в учебный план — лимита часов
        // нет, но фактически поставленные уроки всё равно учитываем.
        if (discipline.IsRv)
        {
            return Ok(new RemainingHoursDto
            {
                GroupId = groupId,
                DisciplineId = disciplineId,
                SemesterNumber = semester,
                HasPlan = false,
                IsRv = true,
                IsSubgrouped = false,
                PlannedHours = 0,
                ScheduledHours = scheduledHours,
                RemainingHours = 0,
                LessonsScheduled = lessonsScheduled,
                LessonsRemaining = 0,
                HoursPerLesson = CurriculumValidationService.AcademicHoursPerLesson
            });
        }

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

        // M18+: реальные практики и экзамены учебного плана в выбранном
        // семестре — только их можно размещать в расписании группы.
        var practices = new List<ScheduleCurriculumPracticeDto>();
        var exams = new List<ScheduleCurriculumExamDto>();
        foreach (var item in items)
        {
            var semesterLoads = item.SemesterLoads
                .Where(load => load.SemesterNumber == semester)
                .ToList();
            var semesterHours = semesterLoads.Sum(load => load.Hours);

            var practiceType = ScheduleSpecialRules.PracticeTypeFromCode(item.Code);
            if (practiceType is not null && semesterHours > 0)
            {
                practices.Add(new ScheduleCurriculumPracticeDto
                {
                    PracticeType = practiceType,
                    PracticeTypeName = ScheduleSpecialRules.PracticeTypeName(practiceType),
                    Code = item.Code,
                    DisciplineId = item.DisciplineId,
                    DisciplineName = item.Discipline?.NameDiscipline ?? string.Empty,
                    SemesterNumber = semester,
                    Hours = semesterHours
                });
            }

            if (semesterLoads.Any(load => load.IsExam))
            {
                var existingExam = exams.FirstOrDefault(e => e.DisciplineId == item.DisciplineId);
                if (existingExam is null)
                {
                    exams.Add(new ScheduleCurriculumExamDto
                    {
                        DisciplineId = item.DisciplineId,
                        DisciplineName = item.Discipline?.NameDiscipline ?? string.Empty,
                        Code = item.Code,
                        SemesterNumber = semester,
                        Hours = semesterHours
                    });
                }
                else
                {
                    existingExam.Hours += semesterHours;
                }
            }
        }

        return Ok(new ScheduleCurriculumDto
        {
            HasPlan = true,
            CurriculumId = curriculum.Id,
            CurriculumName = curriculum.Name,
            SemesterNumber = semester,
            HoursPerLesson = CurriculumValidationService.AcademicHoursPerLesson,
            Disciplines = disciplines,
            Practices = practices,
            Exams = exams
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

        // M18: если урок ведёт заменяющий, основной преподаватель в это время
        // свободен, а занят заменяющий.
        foreach (var entry in existing.Where(e => e.ReplacementTeacherId.HasValue))
        {
            entry.TeacherId = entry.ReplacementTeacherId!.Value;
            entry.ReplacementTeacherId = null;
        }

        // Особые события (практика/экзамен) тоже занимают слоты группы
        // и аудитории экзамена, поэтому генератор должен их учитывать.
        var specialExisting = await _db.ScheduleSpecialEntries
            .AsNoTracking()
            .Include(s => s.Assistants)
            .Where(s => s.Date >= weekStart && s.Date <= weekEnd)
            .ToListAsync();
        existing.AddRange(specialExisting.Select(s => new ScheduleEntry
        {
            Id = -s.Id,
            Date = s.Date,
            DayOfWeek = s.DayOfWeek,
            LessonId = s.LessonId,
            GroupId = s.GroupId,
            TeacherId = 0,
            CabinetId = s.CabinetId ?? 0,
            DisciplineId = -1,
            SemesterNumber = s.SemesterNumber
        }));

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

        // M18: преподаватель и ассистенты экзамена не должны получать уроки
        // в день экзамена — занимаем их на все слоты этого дня.
        var syntheticIndex = 0;
        foreach (var special in specialExisting.Where(s =>
                     (ScheduleSpecialRules.NormalizeKind(s.Kind) ?? s.Kind) == ScheduleSpecialRules.ExamKind))
        {
            var staffIds = new List<int>();
            if (special.TeacherId.HasValue)
                staffIds.Add(special.TeacherId.Value);
            staffIds.AddRange(special.Assistants.Select(a => a.TeacherId));

            foreach (var staffId in staffIds.Distinct())
            {
                foreach (var slot in slots)
                {
                    syntheticIndex++;
                    existing.Add(new ScheduleEntry
                    {
                        Id = -100000 - syntheticIndex,
                        Date = special.Date,
                        DayOfWeek = special.DayOfWeek,
                        LessonId = slot.LessonId,
                        GroupId = -1,
                        TeacherId = staffId,
                        CabinetId = 0,
                        DisciplineId = -1,
                        SemesterNumber = special.SemesterNumber
                    });
                }
            }
        }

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
            // Участие преподавателя в экзамене в этот день проверяет
            // FindDraftConflictsResponseAsync — оно возвращает конфликт type "teacher".
            var error = await ValidateRequestAsync(lesson, checkExamParticipation: false);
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
        entry.ReplacementTeacherId = null;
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

    // --- Замены преподавателей (M18) ---

    /// <summary>
    /// Назначает заменяющего преподавателя на урок. Основной преподаватель
    /// остаётся в записи, замена учитывается при проверке занятости и в
    /// расписании преподавателя-заменяющего.
    /// </summary>
    [Authorize(Roles = "Methodologist,Admin")]
    [HttpPut("{id:int}/replacement")]
    public async Task<IActionResult> SetReplacement(
        int id,
        [FromBody] ScheduleReplacementRequest request)
    {
        var entry = await _db.ScheduleEntries.FirstOrDefaultAsync(e => e.Id == id);
        if (entry is null)
            return NotFound(new { message = "Урок не найден" });

        if (request is null || request.TeacherId <= 0)
            return BadRequest(new { message = "Не указан заменяющий преподаватель" });

        if (request.TeacherId == entry.TeacherId)
            return BadRequest(new { message = "Нельзя заменить преподавателя им же" });

        var replacement = await _db.Users
            .AsNoTracking()
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Id == request.TeacherId);
        if (replacement is null || replacement.Role?.NameRole != "Teacher")
            return BadRequest(new { message = "Заменяющий преподаватель не найден" });

        // Заменяющий уже занят в этом слоте (ведёт другой урок или заменяет
        // кого-то ещё). Урок, где он указан основным, но заменён другим,
        // преподавателя не занимает.
        var busyInSlot = await _db.ScheduleEntries
            .AsNoTracking()
            .AnyAsync(e => e.Id != id &&
                           e.Date == entry.Date &&
                           e.LessonId == entry.LessonId &&
                           ((e.TeacherId == request.TeacherId && e.ReplacementTeacherId == null) ||
                            e.ReplacementTeacherId == request.TeacherId));
        if (busyInSlot)
        {
            return Conflict(new ScheduleConflictResponse
            {
                Message = "Конфликт расписания",
                Conflicts = new List<ScheduleConflictDto>
                {
                    new()
                    {
                        Type = "teacher",
                        EntryId = id,
                        Message = "Преподаватель уже занят в это время"
                    }
                }
            });
        }

        var participatesInExam = await _db.ScheduleSpecialEntries
            .AsNoTracking()
            .AnyAsync(s => s.Date == entry.Date &&
                           (s.TeacherId == request.TeacherId ||
                            s.Assistants.Any(a => a.TeacherId == request.TeacherId)));
        if (participatesInExam)
            return BadRequest(new { message = "Преподаватель участвует в экзамене в этот день" });

        entry.ReplacementTeacherId = request.TeacherId;
        entry.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return Ok(new { id = entry.Id, replacementTeacherId = request.TeacherId });
    }

    /// <summary>Снимает замену с урока: урок снова ведёт основной преподаватель.</summary>
    [Authorize(Roles = "Methodologist,Admin")]
    [HttpDelete("{id:int}/replacement")]
    public async Task<IActionResult> RemoveReplacement(int id)
    {
        var entry = await _db.ScheduleEntries.FirstOrDefaultAsync(e => e.Id == id);
        if (entry is null)
            return NotFound(new { message = "Урок не найден" });

        if (entry.ReplacementTeacherId.HasValue)
        {
            entry.ReplacementTeacherId = null;
            entry.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
        }

        return NoContent();
    }

    // --- Особые события: практика (УП/ПП/ППД) и экзамен ---

    /// <summary>
    /// Раскладывает практику или экзамен по свободным урокам группы:
    /// практика — буквы слова «ПРАКТИКА» на уроках 1–8, экзамен — «ЭКЗАМЕН»
    /// на уроках 1–7 с выбранной аудиторией. Занятые уроки (и занятая
    /// аудитория экзамена) пропускаются. Если передан <see cref="ScheduleSpecialRequest.EntryId"/>,
    /// существующее событие заменяется новым (200 OK), иначе создаётся (201 Created).
    /// </summary>
    [Authorize(Roles = "Methodologist,Admin")]
    [HttpPost("special")]
    public async Task<IActionResult> PlaceSpecial([FromBody] ScheduleSpecialRequest request)
    {
        if (request.Date == default)
            return BadRequest(new { message = "Не указана дата события" });

        var kind = ScheduleSpecialRules.NormalizeKind(request.Kind);
        if (kind is null)
            return BadRequest(new { message = "Неизвестный вид события: ожидается Practice или Exam" });

        var group = await _db.Groups
            .AsNoTracking()
            .Include(g => g.Corpus)
            .FirstOrDefaultAsync(g => g.Id == request.GroupId);
        if (group is null)
            return BadRequest(new { message = "Группа не найдена" });

        var semester = request.SemesterNumber ?? MinSemester;
        if (semester is < MinSemester or > MaxSemester)
            return BadRequest(new { message = "Некорректный номер семестра" });

        string? practiceType = null;
        if (kind == ScheduleSpecialRules.PracticeKind)
        {
            practiceType = ScheduleSpecialRules.NormalizePracticeType(request.PracticeType);
            if (practiceType is null)
                return BadRequest(new { message = "Укажите вид практики: УП, ПП или ППД" });
        }

        // Редактирование существующего события: находим все строки события
        // (все буквы практики/экзамена) по любой его строке.
        List<ScheduleSpecialEntry>? oldEventRows = null;
        var oldEventRowIds = new List<int>();
        if (request.EntryId.HasValue)
        {
            var anchor = await _db.ScheduleSpecialEntries
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == request.EntryId.Value);
            if (anchor is null)
                return NotFound(new { message = "Событие не найдено" });

            var anchorKind = ScheduleSpecialRules.NormalizeKind(anchor.Kind) ?? anchor.Kind;
            var anchorPracticeType = ScheduleSpecialRules.NormalizePracticeType(anchor.PracticeType);
            var candidates = await _db.ScheduleSpecialEntries
                .Include(s => s.Assistants)
                .Where(s => s.Date == anchor.Date &&
                            s.GroupId == anchor.GroupId &&
                            s.Kind == anchor.Kind)
                .ToListAsync();

            oldEventRows = candidates
                .Where(s => (ScheduleSpecialRules.NormalizeKind(s.Kind) ?? s.Kind) == anchorKind &&
                            (anchorKind != ScheduleSpecialRules.PracticeKind ||
                             ScheduleSpecialRules.NormalizePracticeType(s.PracticeType) == anchorPracticeType))
                .ToList();
            oldEventRowIds = oldEventRows.Select(s => s.Id).ToList();
        }

        int? cabinetId = null;
        int? examDisciplineId = null;
        int? examTeacherId = null;
        string? examDisciplineName = null;
        var assistantIds = new List<int>();
        if (kind == ScheduleSpecialRules.ExamKind)
        {
            if (!request.CabinetId.HasValue)
                return BadRequest(new { message = "Для экзамена выберите аудиторию" });

            var cabinet = await _db.Cabinets
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == request.CabinetId.Value);
            if (cabinet is null)
                return BadRequest(new { message = "Кабинет не найден" });

            cabinetId = cabinet.Id;

            // M18: у экзамена обязательны дисциплина и преподаватель,
            // ассистенты — по желанию.
            if (!request.DisciplineId.HasValue)
                return BadRequest(new { message = "Для экзамена выберите дисциплину" });
            var examDiscipline = await _db.Disciplines.AsNoTracking()
                .FirstOrDefaultAsync(d => d.Id == request.DisciplineId.Value);
            if (examDiscipline is null)
                return BadRequest(new { message = "Дисциплина экзамена не найдена" });
            examDisciplineId = request.DisciplineId.Value;
            examDisciplineName = examDiscipline.NameDiscipline;

            if (!request.TeacherId.HasValue)
                return BadRequest(new { message = "Для экзамена выберите преподавателя" });
            var examTeacher = await _db.Users.AsNoTracking()
                .Include(u => u.Role)
                .FirstOrDefaultAsync(u => u.Id == request.TeacherId.Value);
            if (examTeacher is null || examTeacher.Role?.NameRole != "Teacher")
                return BadRequest(new { message = "Преподаватель экзамена не найден" });
            examTeacherId = examTeacher.Id;

            assistantIds = (request.AssistantIds ?? new List<int>())
                .Where(id => id != examTeacherId.Value)
                .Distinct()
                .ToList();
            if (assistantIds.Count > 0)
            {
                var assistantCount = await _db.Users.AsNoTracking()
                    .CountAsync(u => assistantIds.Contains(u.Id) &&
                                     u.Role != null && u.Role.NameRole == "Teacher");
                if (assistantCount != assistantIds.Count)
                    return BadRequest(new { message = "Ассистентом экзамена может быть только преподаватель" });
            }

            // M18: людям, задействованным на экзамене, нельзя вести другие
            // уроки в этот день.
            var staffIds = new List<int> { examTeacherId.Value };
            staffIds.AddRange(assistantIds);
            var hasRegularLessons = await _db.ScheduleEntries.AsNoTracking()
                .AnyAsync(e => e.Date == request.Date &&
                               (staffIds.Contains(e.TeacherId) ||
                                (e.ReplacementTeacherId != null &&
                                 staffIds.Contains(e.ReplacementTeacherId.Value))));
            if (hasRegularLessons)
            {
                return BadRequest(new
                {
                    message = "У преподавателя или ассистента экзамена уже есть уроки в этот день. " +
                              "Освободите день для экзамена."
                });
            }

            var hasOtherExam = await _db.ScheduleSpecialEntries.AsNoTracking()
                .AnyAsync(s => s.Date == request.Date &&
                               !oldEventRowIds.Contains(s.Id) &&
                               (staffIds.Contains(s.TeacherId ?? 0) ||
                                s.Assistants.Any(a => staffIds.Contains(a.TeacherId))));
            if (hasOtherExam)
            {
                return BadRequest(new
                {
                    message = "Преподаватель или ассистент экзамена уже участвует в экзамене в этот день"
                });
            }
        }

        // M18+: практика и экзамен должны существовать в учебном плане
        // группы в выбранном семестре.
        var planError = await ValidateSpecialAgainstCurriculumAsync(
            group, kind, practiceType, examDisciplineId, semester);
        if (planError is not null)
            return BadRequest(new { message = planError });

        var word = ScheduleSpecialRules.WordFor(kind);
        var corpusLessons = await _db.Lessons
            .AsNoTracking()
            .Where(l => l.CorpusId == group.CorpusId)
            .ToListAsync();
        var lessonByNumber = corpusLessons
            .GroupBy(l => ParseLessonNumber(l.NumberLesson))
            .ToDictionary(g => g.Key, g => g.OrderBy(l => l.Id).First());

        var targetLessons = new List<Lesson>();
        for (var number = 1; number <= word.Length; number++)
        {
            if (lessonByNumber.TryGetValue(number, out var lesson))
                targetLessons.Add(lesson);
        }

        var targetLessonIds = targetLessons.Select(l => l.Id).ToList();
        if (targetLessonIds.Count == 0)
            return BadRequest(new { message = "В корпусе группы не настроены звонки для уроков" });

        var occupiedByGroup = (await _db.ScheduleEntries
                .AsNoTracking()
                .Where(e => e.GroupId == group.Id &&
                            e.Date == request.Date &&
                            targetLessonIds.Contains(e.LessonId))
                .Select(e => e.LessonId)
                .Distinct()
                .ToListAsync())
            .Concat(await _db.ScheduleSpecialEntries
                .AsNoTracking()
                .Where(s => s.GroupId == group.Id &&
                            s.Date == request.Date &&
                            targetLessonIds.Contains(s.LessonId) &&
                            !oldEventRowIds.Contains(s.Id))
                .Select(s => s.LessonId)
                .Distinct()
                .ToListAsync())
            .ToHashSet();

        // M18: для экзамена занятость выбранной аудитории на других уроках
        // не должна мешать размещению: экзамен ставится на все свободные
        // у группы уроки 1–7. Учитываем только занятость самой группы.
        var dayOfWeek = ToIsoDayOfWeek(request.Date);
        var newEntries = new List<ScheduleSpecialEntry>();
        foreach (var lesson in targetLessons)
        {
            if (occupiedByGroup.Contains(lesson.Id))
                continue;

            var specialEntry = new ScheduleSpecialEntry
            {
                Date = request.Date,
                DayOfWeek = dayOfWeek,
                LessonId = lesson.Id,
                GroupId = group.Id,
                Kind = kind,
                PracticeType = practiceType,
                CabinetId = cabinetId,
                DisciplineId = examDisciplineId,
                TeacherId = examTeacherId,
                SemesterNumber = semester,
                CreatedAt = DateTime.UtcNow
            };
            foreach (var assistantId in assistantIds)
            {
                specialEntry.Assistants.Add(new ScheduleSpecialAssistant
                {
                    TeacherId = assistantId
                });
            }

            newEntries.Add(specialEntry);
        }

        if (newEntries.Count == 0)
        {
            var reason = kind == ScheduleSpecialRules.ExamKind
                ? "Нет свободных уроков для размещения экзамена"
                : "Нет свободных уроков для размещения практики";
            return BadRequest(new { message = $"{reason}." });
        }

        // При обновлении события старые строки удаляются до вставки новых:
        // уникальный индекс (Date, LessonId, GroupId) в PostgreSQL не даст
        // вставить строку, пока старая ещё не удалена. В реляционном
        // провайдере оба шага выполняются в одной транзакции.
        var isUpdate = request.EntryId.HasValue;
        try
        {
            if (oldEventRows is { Count: > 0 })
            {
                _db.ScheduleSpecialEntries.RemoveRange(oldEventRows);
                if (_db.Database.IsRelational())
                {
                    await using var transaction = await _db.Database.BeginTransactionAsync();
                    try
                    {
                        await _db.SaveChangesAsync();
                        _db.ScheduleSpecialEntries.AddRange(newEntries);
                        await _db.SaveChangesAsync();
                        await transaction.CommitAsync();
                    }
                    catch (DbUpdateException)
                    {
                        await transaction.RollbackAsync();
                        throw;
                    }
                }
                else
                {
                    _db.ScheduleSpecialEntries.AddRange(newEntries);
                    await _db.SaveChangesAsync();
                }
            }
            else
            {
                _db.ScheduleSpecialEntries.AddRange(newEntries);
                await _db.SaveChangesAsync();
            }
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
                        Message = "Слоты группы уже заняты другим событием. Обновите расписание и повторите попытку."
                    }
                }
            });
        }

        var totalCount = word.Length;
        var skippedCount = totalCount - newEntries.Count;
        var practiceName = ScheduleSpecialRules.PracticeTypeName(practiceType);
        var placedLabel = kind == ScheduleSpecialRules.PracticeKind
            ? $"Практика {practiceName}".TrimEnd()
            : string.IsNullOrWhiteSpace(examDisciplineName)
                ? ScheduleSpecialRules.KindLabel(kind)
                : $"{ScheduleSpecialRules.KindLabel(kind)} «{examDisciplineName}»";
        var message = (isUpdate, skippedCount == 0) switch
        {
            (false, true) => $"{placedLabel}: размещено {newEntries.Count} уроков",
            (false, false) => $"{placedLabel}: размещено {newEntries.Count} из {totalCount} уроков, пропущено: {skippedCount}",
            (true, true) => $"{placedLabel}: обновлено {newEntries.Count} уроков",
            (true, false) => $"{placedLabel}: обновлено {newEntries.Count} из {totalCount} уроков, пропущено: {skippedCount}"
        };

        var statusCode = isUpdate
            ? StatusCodes.Status200OK
            : StatusCodes.Status201Created;
        return StatusCode(statusCode, new ScheduleSpecialPlacementDto
        {
            PlacedCount = newEntries.Count,
            SkippedCount = skippedCount,
            TotalCount = totalCount,
            Message = message
        });
    }

    /// <summary>
    /// Убирает практику или экзамен группы на указанную дату. Можно уточнить
    /// вид практики (<paramref name="practiceType"/>) или удалить событие по
    /// идентификатору любой его строки (<paramref name="entryId"/>).
    /// </summary>
    [Authorize(Roles = "Methodologist,Admin")]
    [HttpDelete("special")]
    public async Task<IActionResult> RemoveSpecial(
        [FromQuery] DateOnly? date,
        [FromQuery] int groupId,
        [FromQuery] string? kind,
        [FromQuery] int? entryId = null,
        [FromQuery] string? practiceType = null)
    {
        List<ScheduleSpecialEntry> rows;
        if (entryId.HasValue)
        {
            var anchor = await _db.ScheduleSpecialEntries
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == entryId.Value);
            if (anchor is null)
                return NoContent();

            var anchorKind = ScheduleSpecialRules.NormalizeKind(anchor.Kind) ?? anchor.Kind;
            var anchorPracticeType = ScheduleSpecialRules.NormalizePracticeType(anchor.PracticeType);
            var candidates = await _db.ScheduleSpecialEntries
                .Include(s => s.Assistants)
                .Where(s => s.Date == anchor.Date && s.GroupId == anchor.GroupId)
                .ToListAsync();

            rows = candidates
                .Where(s => (ScheduleSpecialRules.NormalizeKind(s.Kind) ?? s.Kind) == anchorKind &&
                            (anchorKind != ScheduleSpecialRules.PracticeKind ||
                             ScheduleSpecialRules.NormalizePracticeType(s.PracticeType) == anchorPracticeType))
                .ToList();
        }
        else
        {
            if (!date.HasValue)
                return BadRequest(new { message = "Не указана дата события" });

            var normalizedKind = ScheduleSpecialRules.NormalizeKind(kind);
            if (normalizedKind is null)
                return BadRequest(new { message = "Неизвестный вид события: ожидается Practice или Exam" });

            string? normalizedPracticeType = null;
            if (normalizedKind == ScheduleSpecialRules.PracticeKind &&
                !string.IsNullOrWhiteSpace(practiceType))
            {
                normalizedPracticeType = ScheduleSpecialRules.NormalizePracticeType(practiceType);
                if (normalizedPracticeType is null)
                    return BadRequest(new { message = "Неизвестный вид практики: ожидается УП, ПП или ППД" });
            }

            var candidates = await _db.ScheduleSpecialEntries
                .Include(s => s.Assistants)
                .Where(s => s.Date == date.Value && s.GroupId == groupId)
                .ToListAsync();

            rows = candidates
                .Where(s => (ScheduleSpecialRules.NormalizeKind(s.Kind) ?? s.Kind) == normalizedKind &&
                            (normalizedPracticeType is null ||
                             ScheduleSpecialRules.NormalizePracticeType(s.PracticeType) == normalizedPracticeType))
                .ToList();
        }

        if (rows.Count == 0)
            return NoContent();

        _db.ScheduleSpecialEntries.RemoveRange(rows);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>
    /// Проверяет, что практика/экзамен реально есть в учебном плане группы
    /// в нужном семестре. Без плана или без подходящей строки плана событие
    /// размещать нельзя.
    /// </summary>
    private async Task<string?> ValidateSpecialAgainstCurriculumAsync(
        Group group,
        string kind,
        string? practiceType,
        int? examDisciplineId,
        int semester)
    {
        var curriculum = await FindGroupCurriculumAsync(group);
        if (curriculum is null)
            return "У группы нет учебного плана. Настройте учебный план в разделе «Учебные планы».";

        var items = await _db.CurriculumItems
            .AsNoTracking()
            .Include(i => i.Discipline)
            .Include(i => i.SemesterLoads)
            .Where(i => i.CurriculumId == curriculum.Id)
            .ToListAsync();

        if (kind == ScheduleSpecialRules.PracticeKind)
        {
            var hasPractice = items.Any(item =>
            {
                var type = ScheduleSpecialRules.PracticeTypeFromCode(item.Code);
                if (type != practiceType)
                    return false;

                return item.SemesterLoads
                    .Where(load => load.SemesterNumber == semester)
                    .Sum(load => load.Hours) > 0;
            });

            if (!hasPractice)
            {
                var typeName = ScheduleSpecialRules.PracticeTypeName(practiceType);
                return $"В учебном плане группы нет практики {typeName} в семестре {semester}.";
            }

            return null;
        }

        var examItems = items
            .Where(item => item.DisciplineId == examDisciplineId)
            .ToList();
        if (examItems.Count == 0)
        {
            var name = await _db.Disciplines
                .AsNoTracking()
                .Where(d => d.Id == examDisciplineId)
                .Select(d => d.NameDiscipline)
                .FirstOrDefaultAsync();
            return $"Дисциплина «{name}» не входит в учебный план группы в семестре {semester}.";
        }

        var isExam = examItems.Any(item => item.SemesterLoads
            .Any(load => load.SemesterNumber == semester && load.IsExam));
        if (!isExam)
        {
            var name = examItems[0].Discipline?.NameDiscipline ?? string.Empty;
            return $"Дисциплина «{name}» не является экзаменом в учебном плане группы в семестре {semester}.";
        }

        return null;
    }

    // --- Вспомогательные методы ---

    private async Task<string?> ValidateRequestAsync(
        ScheduleEntryRequest request,
        bool checkExamParticipation = true)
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

        // M18: преподавателю и ассистенту экзамена запрещены уроки в день экзамена.
        if (checkExamParticipation)
        {
            var participatesInExam = await _db.ScheduleSpecialEntries
                .AsNoTracking()
                .AnyAsync(s => s.Date == request.Date &&
                               (s.TeacherId == request.TeacherId ||
                                s.Assistants.Any(a => a.TeacherId == request.TeacherId)));
            if (participatesInExam)
                return "Преподаватель участвует в экзамене в этот день";
        }

        var cabinet = await _db.Cabinets.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == request.CabinetId);
        if (cabinet is null)
            return "Кабинет не найден";

        var discipline = await _db.Disciplines.AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == request.DisciplineId);
        if (discipline is null)
            return "Дисциплина не найдена";

        if (discipline.IsRv)
        {
            // M17: «Разговоры о важном» не входят в учебный план и не имеют
            // фиксированной нагрузки. Вести их у группы может только её
            // классный руководитель; занятия всегда проводятся для всей группы.
            if (request.SubgroupId.HasValue)
                return "Разговоры о важном проводятся для всей группы без деления на подгруппы";

            var isClassTeacher = await _db.ClassTeachers.AsNoTracking()
                .AnyAsync(ct => ct.GroupId == request.GroupId &&
                                ct.TeacherId == request.TeacherId);
            if (!isClassTeacher)
            {
                return $"«{discipline.NameDiscipline}» может вести только классный руководитель группы. " +
                       "Назначьте преподавателя классным руководителем в разделе «Классные руководители».";
            }
        }
        else
        {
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

        // M17: у «Разговоров о важном» нет часов учебного плана и лимита.
        if (await _db.Disciplines.AsNoTracking()
                .AnyAsync(d => d.Id == request.DisciplineId && d.IsRv))
            return null;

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

        // M17: «Разговоры о важном» не входят в учебный план и не ограничены
        // его часами.
        var rvDisciplineIds = await _db.Disciplines
            .AsNoTracking()
            .Where(d => d.IsRv)
            .Select(d => d.Id)
            .ToListAsync();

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

            if (rvDisciplineIds.Contains(lesson.DisciplineId))
                continue;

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
            .Include(e => e.ReplacementTeacher)
            .Include(e => e.Cabinet)
            .Where(e => dates.Contains(e.Date))
            .ToListAsync();

        var specialEntries = await _db.ScheduleSpecialEntries
            .AsNoTracking()
            .Include(s => s.Group)
            .Include(s => s.Cabinet)
            .Include(s => s.Teacher)
            .Include(s => s.Discipline)
            .Include(s => s.Assistants).ThenInclude(a => a.Teacher)
            .Where(s => dates.Contains(s.Date))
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

            var lessonSpecials = specialEntries
                .Where(s => s.Date == lesson.Date)
                .ToList();
            var specialConflicts = FindSpecialConflicts(
                lesson.GroupId,
                lesson.CabinetId,
                lesson.TeacherId,
                lessonSpecials.Where(s => s.LessonId == lesson.LessonId),
                lessonSpecials);

            if (conflicts.Count > 0 || specialConflicts.Count > 0)
            {
                var entriesById = existing.ToDictionary(e => e.Id);
                foreach (var entry in accepted)
                    entriesById[entry.Id] = entry;

                var details = conflicts.Select(conflict =>
                {
                    var other = entriesById[conflict.EntryId];

                    var groupNumber = other.Group?.NumberGroup
                                      ?? groupNumbers.GetValueOrDefault(other.GroupId);
                    var teacherName = FormatTeacherName(
                        other.ReplacementTeacherId.HasValue ? other.ReplacementTeacher : other.Teacher);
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
                details.AddRange(specialConflicts);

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
            .Include(e => e.ReplacementTeacher)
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

        // M18: для преподавателя важны все особые события дня (в день
        // экзамена ему запрещены любые уроки), для группы и кабинета — слот.
        var daySpecials = await _db.ScheduleSpecialEntries
            .AsNoTracking()
            .Include(s => s.Group)
            .Include(s => s.Cabinet)
            .Include(s => s.Teacher)
            .Include(s => s.Discipline)
            .Include(s => s.Assistants).ThenInclude(a => a.Teacher)
            .Where(s => s.Date == request.Date)
            .ToListAsync();
        var specialConflicts = FindSpecialConflicts(
            request.GroupId,
            request.CabinetId,
            request.TeacherId,
            daySpecials.Where(s => s.LessonId == request.LessonId),
            daySpecials);

        if (conflicts.Count == 0 && specialConflicts.Count == 0)
            return null;

        var entriesById = existing.ToDictionary(e => e.Id);

        var details = conflicts.Select(c =>
        {
            var other = entriesById[c.EntryId];
            var actualTeacher = other.ReplacementTeacherId.HasValue
                ? other.ReplacementTeacher
                : other.Teacher;
            var message = c.Type switch
            {
                ScheduleConflictType.Group =>
                    $"Группа {other.Group?.NumberGroup} уже занята в это время",
                ScheduleConflictType.Teacher =>
                    $"Преподаватель {FormatTeacherName(actualTeacher)} уже занят в это время",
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
        details.AddRange(specialConflicts);

        return Conflict(new ScheduleConflictResponse
        {
            Message = "Конфликт расписания",
            Conflicts = details
        });
    }

    /// <summary>
    /// Проверяет, не занят ли слот группы или аудитория особым событием
    /// (практикой/экзаменом). Особые события занимают слот независимо от
    /// семестра. Преподавателю запрещены любые уроки в день экзамена, где он
    /// преподаватель или ассистент (M18).
    /// </summary>
    private static List<ScheduleConflictDto> FindSpecialConflicts(
        int groupId,
        int cabinetId,
        int teacherId,
        IEnumerable<ScheduleSpecialEntry> slotSpecials,
        IEnumerable<ScheduleSpecialEntry> daySpecials)
    {
        var conflicts = new List<ScheduleConflictDto>();
        foreach (var special in slotSpecials)
        {
            var label = SpecialEventLabel(special);
            if (string.IsNullOrEmpty(label))
                label = "особым событием";

            if (special.GroupId == groupId)
            {
                conflicts.Add(new ScheduleConflictDto
                {
                    Type = "group",
                    EntryId = special.Id,
                    Message = $"Группа {special.Group?.NumberGroup} уже занята: {label}"
                });
            }

            if (cabinetId != 0 && special.CabinetId.HasValue && special.CabinetId.Value == cabinetId)
            {
                conflicts.Add(new ScheduleConflictDto
                {
                    Type = "cabinet",
                    EntryId = special.Id,
                    Message = $"Кабинет {special.Cabinet?.NumCab} уже занят: {label}"
                });
            }
        }

        if (teacherId != 0)
        {
            // Один экзамен занимает несколько слотов дня — сообщаем о нём один раз.
            var addedExams = new HashSet<(int GroupId, int? DisciplineId, int? TeacherId)>();
            foreach (var special in daySpecials)
            {
                var isTeacher = special.TeacherId == teacherId;
                var assistant = isTeacher
                    ? null
                    : special.Assistants.FirstOrDefault(a => a.TeacherId == teacherId);
                if (!isTeacher && assistant is null)
                    continue;

                if (!addedExams.Add((special.GroupId, special.DisciplineId, special.TeacherId)))
                    continue;

                var teacherName = isTeacher
                    ? FormatTeacherName(special.Teacher)
                    : FormatTeacherName(assistant?.Teacher);
                if (string.IsNullOrWhiteSpace(teacherName))
                    teacherName = "Преподавателя";

                conflicts.Add(new ScheduleConflictDto
                {
                    Type = "teacher",
                    EntryId = special.Id,
                    Message = $"{teacherName}: преподаватель участвует в экзамене в этот день"
                });
            }
        }

        return conflicts;
    }

    /// <summary>
    /// Подпись особого события для сообщений о конфликтах: у экзамена вместо
    /// общего «Экзамен» показываем название дисциплины.
    /// </summary>
    private static string SpecialEventLabel(ScheduleSpecialEntry special)
    {
        var kind = ScheduleSpecialRules.NormalizeKind(special.Kind);
        if (kind == ScheduleSpecialRules.ExamKind)
        {
            var name = special.Discipline?.NameDiscipline;
            return string.IsNullOrWhiteSpace(name)
                ? "Экзамен"
                : $"Экзамен «{name}»";
        }

        return ScheduleSpecialRules.SpecialLabel(kind, special.PracticeType);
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
            .Include(e => e.ReplacementTeacher)
            .Include(e => e.Cabinet).ThenInclude(c => c!.Corpus)
            .Include(e => e.Discipline)
            .Where(e => (e.TeacherId == teacher.Id || e.ReplacementTeacherId == teacher.Id) &&
                        e.Date >= weekStart &&
                        e.Date <= weekEnd &&
                        (!semester.HasValue || e.SemesterNumber == semester.Value))
            .OrderBy(e => e.Date)
            .ThenBy(e => e.Lesson!.NumberLesson)
            .ToListAsync();

        // Особые события: преподаватель видит практику/экзамен групп, с
        // которыми работает, а также экзамены, где он преподаватель или
        // ассистент (M18).
        var teacherGroupIds = await _db.ScheduleEntries
            .AsNoTracking()
            .Where(e => e.TeacherId == teacher.Id || e.ReplacementTeacherId == teacher.Id)
            .Select(e => e.GroupId)
            .Distinct()
            .ToListAsync();

        var specialEntries = await _db.ScheduleSpecialEntries
            .AsNoTracking()
            .Include(s => s.Lesson)
            .Include(s => s.Group)
            .Include(s => s.Cabinet).ThenInclude(c => c!.Corpus)
            .Include(s => s.Teacher)
            .Include(s => s.Discipline)
            .Include(s => s.Assistants).ThenInclude(a => a.Teacher)
            .Where(s => (teacherGroupIds.Contains(s.GroupId) ||
                         s.TeacherId == teacher.Id ||
                         s.Assistants.Any(a => a.TeacherId == teacher.Id)) &&
                        s.Date >= weekStart &&
                        s.Date <= weekEnd &&
                        (!semester.HasValue || s.SemesterNumber == semester.Value))
            .OrderBy(s => s.Date)
            .ThenBy(s => s.Lesson!.NumberLesson)
            .ToListAsync();

        var lessonEntities = entries
            .Select(e => e.Lesson!)
            .Concat(specialEntries.Select(s => s.Lesson!))
            .GroupBy(l => l.Id)
            .Select(g => g.First())
            .OrderBy(l => l.NumberLesson)
            .ToList();
        var lessons = lessonEntities
            .Select(MapLesson)
            .ToList();

        var disciplines = entries
            .Select(e => e.Discipline?.NameDiscipline ?? string.Empty)
            .Concat(specialEntries.Select(s => s.Discipline?.NameDiscipline ?? string.Empty))
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct()
            .OrderBy(name => name)
            .ToList();

        var dayEntries = entries.Select(MapEntry)
            .Concat(specialEntries.Select(MapSpecialEntry))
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
            Days = BuildDays(dayEntries, weekStart)
        };
    }

    private static List<ScheduleDayDto> BuildDays(
        IEnumerable<ScheduleEntryDto> entries,
        DateOnly weekStart)
    {
        var byDate = entries
            .GroupBy(e => e.Date)
            .ToDictionary(g => g.Key, g => g.OrderBy(e => e.LessonNumber)
                                            .ThenBy(e => e.Id)
                                            .ToList());

        var days = new List<ScheduleDayDto>();
        for (var offset = 0; offset <= LastStudyDay - FirstStudyDay; offset++)
        {
            var date = weekStart.AddDays(offset);
            var formatted = FormatDate(date);
            days.Add(new ScheduleDayDto
            {
                DayOfWeek = ToIsoDayOfWeek(date),
                Date = formatted,
                Entries = byDate.GetValueOrDefault(formatted) ?? new List<ScheduleEntryDto>()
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
        IsReplacement = entry.ReplacementTeacherId.HasValue,
        ReplacementTeacherId = entry.ReplacementTeacherId,
        ReplacementTeacher = entry.ReplacementTeacherId.HasValue
            ? FormatTeacherName(entry.ReplacementTeacher)
            : string.Empty
    };

    private static ScheduleEntryDto MapSpecialEntry(ScheduleSpecialEntry entry)
    {
        var kind = ScheduleSpecialRules.NormalizeKind(entry.Kind) ?? entry.Kind;
        var practiceType = ScheduleSpecialRules.NormalizePracticeType(entry.PracticeType);
        var lessonNumber = ParseLessonNumber(entry.Lesson?.NumberLesson);
        var practiceTypeName = ScheduleSpecialRules.PracticeTypeName(practiceType);
        var isExam = kind == ScheduleSpecialRules.ExamKind;
        // M18+: у экзамена в сетке и сообщениях показываем название дисциплины,
        // а не общее слово «Экзамен».
        var specialLabel = isExam
            ? string.IsNullOrWhiteSpace(entry.Discipline?.NameDiscipline)
                ? ScheduleSpecialRules.SpecialLabel(kind, practiceType)
                : entry.Discipline!.NameDiscipline
            : ScheduleSpecialRules.SpecialLabel(kind, practiceType);
        var assistants = isExam
            ? entry.Assistants.OrderBy(a => a.Id).ToList()
            : new List<ScheduleSpecialAssistant>();

        return new ScheduleEntryDto
        {
            Id = entry.Id,
            Date = FormatDate(entry.Date),
            DayOfWeek = entry.DayOfWeek,
            LessonId = entry.LessonId,
            LessonNumber = lessonNumber,
            TimeStart = entry.Lesson?.TimeStart.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty,
            TimeEnd = entry.Lesson?.TimeEnd.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty,
            DisciplineId = isExam ? entry.DisciplineId ?? 0 : 0,
            Discipline = isExam
                ? entry.Discipline?.NameDiscipline ?? specialLabel
                : specialLabel,
            TeacherId = isExam ? entry.TeacherId ?? 0 : 0,
            Teacher = isExam ? FormatTeacherName(entry.Teacher) : string.Empty,
            CabinetId = entry.CabinetId ?? 0,
            Cabinet = entry.Cabinet?.NumCab ?? string.Empty,
            GroupId = entry.GroupId,
            GroupNumber = entry.Group?.NumberGroup ?? string.Empty,
            SubgroupId = null,
            SubgroupNumber = string.Empty,
            CorpusName = entry.Cabinet?.Corpus?.NameCorpus ?? entry.Group?.Corpus?.NameCorpus ?? string.Empty,
            SemesterNumber = entry.SemesterNumber,
            IsReplacement = false,
            IsSpecial = true,
            SpecialKind = kind,
            SpecialKindLabel = ScheduleSpecialRules.KindLabel(kind),
            PracticeType = practiceType ?? string.Empty,
            PracticeTypeName = practiceTypeName,
            Letter = ScheduleSpecialRules.LetterFor(kind, lessonNumber),
            SpecialLabel = specialLabel,
            AssistantIds = assistants.Select(a => a.TeacherId).ToList(),
            Assistants = assistants
                .Select(a => FormatTeacherName(a.Teacher))
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .ToList()
        };
    }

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
