using System.Globalization;
using API_ARK.DTOs;
using API_ARK.Services;
using ARK_Domain.Entities;
using ARK_Domain.Services;
using ARK_Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_ARK.Controllers;

/// <summary>
/// Выгрузка общего расписания корпуса на выбранный день в PDF.
/// Публичный endpoint (как и чтение расписания в ScheduleController).
/// </summary>
[ApiController]
[Route("api/schedule")]
public class SchedulePdfController : ControllerBase
{
    private readonly AppDbContext _db;

    public SchedulePdfController(AppDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// GET api/schedule/pdf?corpusId=1&amp;date=2026-12-02&amp;groupId=5&amp;semester=1
    /// groupId не указан или 0 — все группы корпуса.
    /// </summary>
    [AllowAnonymous]
    [HttpGet("pdf")]
    public async Task<IActionResult> GetSchedulePdf(
        [FromQuery] int corpusId,
        [FromQuery] DateOnly? date,
        [FromQuery] int? groupId,
        [FromQuery] int? semester)
    {
        if (corpusId <= 0)
            return BadRequest(new { message = "Не указан корпус" });

        var corpus = await _db.Corpus
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == corpusId);
        if (corpus is null)
            return NotFound(new { message = "Корпус не найден" });

        var day = date ?? DateOnly.FromDateTime(DateTime.UtcNow);

        var lessons = await _db.Lessons
            .AsNoTracking()
            .Where(l => l.CorpusId == corpusId)
            .OrderBy(l => l.NumberLesson)
            .ToListAsync();

        var allGroups = await _db.Groups
            .AsNoTracking()
            .Include(g => g.Course)
            .Where(g => g.CorpusId == corpusId)
            .OrderBy(g => g.NumberGroup)
            .ToListAsync();

        var selectedGroup = groupId is > 0
            ? allGroups.FirstOrDefault(g => g.Id == groupId.Value)
            : null;
        if (groupId is > 0 && selectedGroup is null)
            return NotFound(new { message = "Группа не найдена в выбранном корпусе" });

        var groups = selectedGroup is null
            ? allGroups
            : new List<Group> { selectedGroup };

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

        var schedule = new CorpusScheduleDto
        {
            CorpusId = corpus.Id,
            CorpusName = corpus.NameCorpus,
            Date = FormatDate(day),
            DayOfWeek = ToIsoDayOfWeek(day),
            Lessons = lessons.Select(MapLesson).ToList(),
            Groups = groups.Select(g => new CorpusScheduleGroupDto
            {
                GroupId = g.Id,
                NumberGroup = g.NumberGroup,
                CourseName = g.Course?.NameCourse ?? string.Empty,
                Entries = entriesByGroup.GetValueOrDefault(g.Id) ?? new List<ScheduleEntryDto>()
            }).ToList()
        };

        var pdf = SchedulePdfBuilder.Build(schedule, day, selectedGroup?.NumberGroup);

        var fileName = selectedGroup is null
            ? $"расписание-{FormatDate(day)}.pdf"
            : $"расписание-{selectedGroup.NumberGroup}-{FormatDate(day)}.pdf";

        return File(pdf, "application/pdf", fileName);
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

        var name = $"{user.LastName} {initials}".Trim();
        return string.IsNullOrWhiteSpace(name) ? user.Login : name;
    }
}
