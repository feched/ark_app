using System.Globalization;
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

    private readonly AppDbContext _db;

    public ScheduleController(AppDbContext db)
    {
        _db = db;
    }

    // --- Чтение расписания (публичное) ---

    [AllowAnonymous]
    [HttpGet("group/{groupId:int}")]
    public async Task<IActionResult> GetGroupSchedule(int groupId, [FromQuery] DateOnly? date)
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
                        e.DayOfWeek <= LastStudyDay)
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

    [AllowAnonymous]
    [HttpGet("teacher/{teacherId:int}")]
    public async Task<IActionResult> GetTeacherSchedule(int teacherId, [FromQuery] DateOnly? date)
    {
        var teacher = await _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == teacherId);

        if (teacher is null)
            return NotFound(new { message = "Преподаватель не найден" });

        var weekStart = GetWeekStart(date ?? DateOnly.FromDateTime(DateTime.UtcNow));

        var entries = await _db.ScheduleEntries
            .AsNoTracking()
            .Include(e => e.Lesson)
            .Include(e => e.Group)
            .Include(e => e.Teacher)
            .Include(e => e.Cabinet).ThenInclude(c => c!.Corpus)
            .Include(e => e.Discipline)
            .Where(e => e.TeacherId == teacherId &&
                        e.DayOfWeek >= FirstStudyDay &&
                        e.DayOfWeek <= LastStudyDay)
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

        return Ok(new TeacherScheduleDto
        {
            TeacherId = teacher.Id,
            TeacherName = FormatTeacherName(teacher),
            WeekStart = FormatDate(weekStart),
            Lessons = lessons,
            Days = BuildDays(entries, weekStart)
        });
    }

    [AllowAnonymous]
    [HttpGet("corpus/{corpusId:int}")]
    public async Task<IActionResult> GetCorpusSchedule(int corpusId, [FromQuery] DateOnly? date)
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
            .Include(e => e.Teacher)
            .Include(e => e.Cabinet).ThenInclude(c => c!.Corpus)
            .Include(e => e.Discipline)
            .Where(e => groupIds.Contains(e.GroupId) && e.DayOfWeek == dayOfWeek)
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
                CourseName = g.Course?.NameCourse ?? string.Empty,
                Entries = entriesByGroup.GetValueOrDefault(g.Id) ?? new List<ScheduleEntryDto>()
            }).ToList()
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

        var conflict = await FindConflictsResponseAsync(id, request);
        if (conflict is not null)
            return conflict;

        entry.DayOfWeek = request.DayOfWeek;
        entry.LessonId = request.LessonId;
        entry.GroupId = request.GroupId;
        entry.TeacherId = request.TeacherId;
        entry.CabinetId = request.CabinetId;
        entry.DisciplineId = request.DisciplineId;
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

    // --- Вспомогательные методы ---

    private async Task<string?> ValidateRequestAsync(ScheduleEntryRequest request)
    {
        if (request.DayOfWeek is < FirstStudyDay or > 7)
            return "Некорректный день недели";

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

    private async Task<IActionResult?> FindConflictsResponseAsync(int? currentEntryId, ScheduleEntryRequest request)
    {
        var existing = await _db.ScheduleEntries
            .AsNoTracking()
            .Include(e => e.Group)
            .Include(e => e.Teacher)
            .Include(e => e.Cabinet)
            .Where(e => e.DayOfWeek == request.DayOfWeek &&
                        e.LessonId == request.LessonId &&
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
}
