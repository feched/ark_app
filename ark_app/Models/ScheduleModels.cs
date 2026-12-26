using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ark_app.Models;

public class ScheduleLessonDto
{
    public int Id { get; set; }
    public int Number { get; set; }
    public string TimeStart { get; set; } = string.Empty;
    public string TimeEnd { get; set; } = string.Empty;

    public string NumberLabel => $"{Number} урок";
    public string TimeRange => $"{TimeStart} — {TimeEnd}";
}

public class ScheduleEntryDto
{
    public int Id { get; set; }
    public string Date { get; set; } = string.Empty;
    public int DayOfWeek { get; set; }
    public int LessonId { get; set; }
    public int LessonNumber { get; set; }
    public string TimeStart { get; set; } = string.Empty;
    public string TimeEnd { get; set; } = string.Empty;
    public int DisciplineId { get; set; }
    public string Discipline { get; set; } = string.Empty;
    public int TeacherId { get; set; }
    public string Teacher { get; set; } = string.Empty;
    public int CabinetId { get; set; }
    public string Cabinet { get; set; } = string.Empty;
    public int GroupId { get; set; }
    public string GroupNumber { get; set; } = string.Empty;
    public int? SubgroupId { get; set; }
    public string SubgroupNumber { get; set; } = string.Empty;
    public string CorpusName { get; set; } = string.Empty;
    public int SemesterNumber { get; set; }
    public bool IsReplacement { get; set; }

    // M18: заменяющий преподаватель (исходный остаётся в TeacherId/Teacher).
    public int? ReplacementTeacherId { get; set; }
    public string ReplacementTeacher { get; set; } = string.Empty;

    // M16/M18: особая запись — буква практики или экзамена.
    public bool IsSpecial { get; set; }
    public string SpecialKind { get; set; } = string.Empty;
    public string SpecialKindLabel { get; set; } = string.Empty;
    public string PracticeType { get; set; } = string.Empty;
    public string PracticeTypeName { get; set; } = string.Empty;
    public string Letter { get; set; } = string.Empty;
    public string SpecialLabel { get; set; } = string.Empty;

    /// <summary>Ассистенты преподавателя (только для экзамена).</summary>
    public List<int> AssistantIds { get; set; } = new();
    public List<string> Assistants { get; set; } = new();

    public bool HasSubgroup => SubgroupId.HasValue;
    public string SubgroupLabel => HasSubgroup ? $"(Подгруппа {SubgroupNumber})" : string.Empty;
    public string DisplayTeacher => IsReplacement && !string.IsNullOrWhiteSpace(ReplacementTeacher)
        ? $"{ReplacementTeacher} (замена)"
        : Teacher;
    public string AssistantLine => Assistants.Count == 0
        ? string.Empty
        : $"Ассистенты: {string.Join(", ", Assistants)}";
    public string DisciplineWithSubgroup => IsSpecial
        ? $"{Letter} · {SpecialLabel}".Trim(' ', '·')
        : HasSubgroup
            ? $"{Discipline} {SubgroupLabel}"
            : Discipline;

    public string CabinetLabel => string.IsNullOrWhiteSpace(Cabinet) ? string.Empty : $"Ауд. {Cabinet}";
}

public class ScheduleDayDto
{
    public int DayOfWeek { get; set; }
    public string Date { get; set; } = string.Empty;
    public List<ScheduleEntryDto> Entries { get; set; } = new();
}

public class GroupScheduleDto
{
    public int GroupId { get; set; }
    public string GroupNumber { get; set; } = string.Empty;
    public int CorpusId { get; set; }
    public string WeekStart { get; set; } = string.Empty;
    public List<ScheduleLessonDto> Lessons { get; set; } = new();
    public List<ScheduleDayDto> Days { get; set; } = new();
}

public class CorpusScheduleGroupDto
{
    public int GroupId { get; set; }
    public string NumberGroup { get; set; } = string.Empty;
    public string CourseName { get; set; } = string.Empty;
    public List<ScheduleEntryDto> Entries { get; set; } = new();
}

public class CorpusScheduleDto
{
    public int CorpusId { get; set; }
    public string CorpusName { get; set; } = string.Empty;
    public string Date { get; set; } = string.Empty;
    public int DayOfWeek { get; set; }
    public List<ScheduleLessonDto> Lessons { get; set; } = new();
    public List<CorpusScheduleGroupDto> Groups { get; set; } = new();
}

public class TeacherDto
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
}

/// <summary>Дисциплины преподавателя и закреплённые за ним группы.</summary>
public class TeacherDisciplinesDto
{
    public int TeacherId { get; set; }
    public string TeacherName { get; set; } = string.Empty;
    public List<TeacherDisciplineItemDto> Disciplines { get; set; } = new();

    /// <summary>Замены преподавателя (M18): только если они есть.</summary>
    public List<TeacherReplacementDto> Replacements { get; set; } = new();
}

/// <summary>Урок, который преподаватель ведёт вместо коллеги (M18).</summary>
public class TeacherReplacementDto
{
    public int EntryId { get; set; }
    public int DisciplineId { get; set; }
    public string Discipline { get; set; } = string.Empty;
    public string GroupNumber { get; set; } = string.Empty;
    public string Date { get; set; } = string.Empty;
    public int LessonNumber { get; set; }
    public string TimeStart { get; set; } = string.Empty;
    public string TimeEnd { get; set; } = string.Empty;
    public string OriginalTeacher { get; set; } = string.Empty;

    public string OriginalTeacherLine => string.IsNullOrWhiteSpace(OriginalTeacher)
        ? string.Empty
        : $"Вместо: {OriginalTeacher}";

    public string Title => string.IsNullOrWhiteSpace(GroupNumber)
        ? Discipline
        : $"{Discipline} · группа {GroupNumber}";
    public string WhenLabel
    {
        get
        {
            var date = DateTime.TryParseExact(Date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var parsed)
                ? parsed.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
                : Date;
            var time = string.IsNullOrWhiteSpace(TimeStart)
                ? string.Empty
                : string.IsNullOrWhiteSpace(TimeEnd)
                    ? $" · {TimeStart}"
                    : $" · {TimeStart}–{TimeEnd}";
            return $"{date} · {LessonNumber} урок{time}";
        }
    }
}

public class TeacherDisciplineItemDto
{
    public int DisciplineId { get; set; }
    public string Discipline { get; set; } = string.Empty;
    public List<string> Groups { get; set; } = new();
    public int? TotalHours { get; set; }
    public bool IsSubgrouped { get; set; }
    public bool IsRv { get; set; }

    public bool HasHours => TotalHours.HasValue;
    public string HoursValueLabel => TotalHours.HasValue
        ? $"{TotalHours.Value} ч."
        : string.Empty;
    public string HoursLabel => TotalHours.HasValue
        ? $"{TotalHours.Value} ч." + (IsSubgrouped ? " · по подгруппам" : string.Empty)
        : string.Empty;
    public string SubgroupMarker => IsSubgrouped ? "по подгруппам" : string.Empty;

    public string GroupsLine =>
        Groups.Count == 0 ? "Группы не закреплены" : $"Группы: {string.Join(", ", Groups)}";
}

/// <summary>Личное расписание преподавателя, полученное по JWT.</summary>
public class TeacherScheduleDto
{
    public int TeacherId { get; set; }
    public string TeacherName { get; set; } = string.Empty;
    public string TeacherFullName { get; set; } = string.Empty;
    public List<string> Disciplines { get; set; } = new();
    public int SemesterNumber { get; set; }
    public string WeekStart { get; set; } = string.Empty;
    public List<ScheduleLessonDto> Lessons { get; set; } = new();
    public List<ScheduleDayDto> Days { get; set; } = new();

    public string DisciplinesLine => string.Join(", ", Disciplines);
}

public class ScheduleEntryRequest
{
    public DateOnly Date { get; set; }
    public int DayOfWeek { get; set; }
    public int LessonId { get; set; }
    public int GroupId { get; set; }
    public int? SubgroupId { get; set; }
    public int TeacherId { get; set; }
    public int CabinetId { get; set; }
    public int DisciplineId { get; set; }
    public int SemesterNumber { get; set; } = 1;
}

public class RemainingHoursDto
{
    public int GroupId { get; set; }
    public int DisciplineId { get; set; }
    public int SemesterNumber { get; set; }
    public bool HasPlan { get; set; }
    public int Planned { get; set; }
    public int Scheduled { get; set; }
    public int Remaining { get; set; }
    public int LessonsScheduled { get; set; }
    public int LessonsRemaining { get; set; }
    public int HoursPerLesson { get; set; }
    public bool IsSubgrouped { get; set; }
    public bool IsRv { get; set; }
}

public class ScheduleCurriculumDisciplineDto
{
    public int DisciplineId { get; set; }
    public string DisciplineName { get; set; } = string.Empty;
    public string? Code { get; set; }
    public bool IsSubgrouped { get; set; }
    public int Planned { get; set; }
    public int Scheduled { get; set; }
    public int Remaining { get; set; }
    public int LessonsScheduled { get; set; }
    public int LessonsRemaining { get; set; }
}

public class ScheduleCurriculumPracticeDto
{
    public string PracticeType { get; set; } = string.Empty;
    public string PracticeTypeName { get; set; } = string.Empty;
    public string? Code { get; set; }
    public int DisciplineId { get; set; }
    public string DisciplineName { get; set; } = string.Empty;
    public int SemesterNumber { get; set; }
    public int Hours { get; set; }

    public string DisplayLabel
    {
        get
        {
            var name = !string.IsNullOrWhiteSpace(PracticeTypeName)
                ? PracticeTypeName
                : PracticeType;
            var code = string.IsNullOrWhiteSpace(Code) ? string.Empty : $"{Code} · ";
            var hours = Hours > 0 ? $", {Hours} ч." : string.Empty;
            return $"{code}{name}{hours}".Trim();
        }
    }
}

public class ScheduleCurriculumExamDto
{
    public int DisciplineId { get; set; }
    public string DisciplineName { get; set; } = string.Empty;
    public string? Code { get; set; }
    public int SemesterNumber { get; set; }
    public int Hours { get; set; }

    public string DisplayLabel
    {
        get
        {
            var code = string.IsNullOrWhiteSpace(Code) ? string.Empty : $"{Code} · ";
            var hours = Hours > 0 ? $" · {Hours} ч." : string.Empty;
            return $"{code}{DisciplineName}{hours}".Trim();
        }
    }
}

public class ScheduleCurriculumDto
{
    public bool HasPlan { get; set; }
    public int? CurriculumId { get; set; }
    public string? CurriculumName { get; set; }
    public int SemesterNumber { get; set; }
    public int HoursPerLesson { get; set; }
    public List<ScheduleCurriculumDisciplineDto> Disciplines { get; set; } = new();
    public List<ScheduleCurriculumPracticeDto> Practices { get; set; } = new();
    public List<ScheduleCurriculumExamDto> Exams { get; set; } = new();
}

public class ScheduleConflictDto
{
    public string Type { get; set; } = string.Empty;
    public int EntryId { get; set; }
    public string Message { get; set; } = string.Empty;
}

public class ScheduleConflictResponse
{
    public string Message { get; set; } = string.Empty;
    public List<ScheduleConflictDto> Conflicts { get; set; } = new();
}

public class ScheduleSaveResult
{
    public bool Success { get; init; }
    public string? Error { get; init; }
    public List<string> Conflicts { get; init; } = new();

    public static ScheduleSaveResult Ok() => new() { Success = true };
    public static ScheduleSaveResult Fail(string error, List<string>? conflicts = null) =>
        new() { Success = false, Error = error, Conflicts = conflicts ?? new List<string>() };
}

/// <summary>Запрос на размещение практики (УП/ПП/ППД) или экзамена.</summary>
public class ScheduleSpecialRequest
{
    /// <summary>Идентификатор строки редактируемого события (не задаётся при создании).</summary>
    public int? EntryId { get; set; }

    public DateOnly Date { get; set; }
    public int GroupId { get; set; }
    public string Kind { get; set; } = string.Empty;
    public string? PracticeType { get; set; }
    public int? CabinetId { get; set; }
    public int? DisciplineId { get; set; }
    public int? TeacherId { get; set; }
    public List<int>? AssistantIds { get; set; }
    public int? SemesterNumber { get; set; }
}

public class ScheduleSpecialPlacementDto
{
    public int PlacedCount { get; set; }
    public int SkippedCount { get; set; }
    public int TotalCount { get; set; }
    public string Message { get; set; } = string.Empty;
}

public class ScheduleSpecialResult
{
    public bool Success { get; init; }
    public string? Error { get; init; }
    public int PlacedCount { get; init; }
    public int SkippedCount { get; init; }
    public int TotalCount { get; init; }
    public string? Message { get; init; }

    public static ScheduleSpecialResult Ok(ScheduleSpecialPlacementDto dto, string? fallbackMessage = null) => new()
    {
        Success = true,
        PlacedCount = dto.PlacedCount,
        SkippedCount = dto.SkippedCount,
        TotalCount = dto.TotalCount,
        Message = string.IsNullOrWhiteSpace(dto.Message) ? fallbackMessage : dto.Message
    };

    public static ScheduleSpecialResult Fail(string? error) =>
        new() { Success = false, Error = error };
}

/// <summary>Урок, предложенный генератором черновика.</summary>
public class GeneratedLessonDto
{
    public DateOnly Date { get; set; }
    public int DayOfWeek { get; set; }
    public int LessonId { get; set; }
    public int LessonNumber { get; set; }
    public string TimeStart { get; set; } = string.Empty;
    public string TimeEnd { get; set; } = string.Empty;
    public int DisciplineId { get; set; }
    public string Discipline { get; set; } = string.Empty;
    public int TeacherId { get; set; }
    public string Teacher { get; set; } = string.Empty;
    public int CabinetId { get; set; }
    public string Cabinet { get; set; } = string.Empty;
    public int GroupId { get; set; }
    public string GroupNumber { get; set; } = string.Empty;
    public int SemesterNumber { get; set; }

    public string DayName => DayOfWeek switch
    {
        1 => "Понедельник",
        2 => "Вторник",
        3 => "Среда",
        4 => "Четверг",
        5 => "Пятница",
        6 => "Суббота",
        _ => "Воскресенье"
    };

    public string PreviewText =>
        $"{DateName}, {LessonNumber} урок — {Discipline}, ауд. {Cabinet}";

    private string DateName
    {
        get
        {
            if (Date == default)
                return DayName;

            var culture = CultureInfo.GetCultureInfo("ru-RU");
            var text = Date.ToString("dddd, d MMMM yyyy", culture);
            return char.ToUpper(text[0], culture) + text[1..];
        }
    }

    public string DetailsText =>
        string.IsNullOrWhiteSpace(Teacher) ? TimeRange : $"{TimeRange} · {Teacher}";

    public string TimeRange => $"{TimeStart} — {TimeEnd}";
}

/// <summary>Дисциплина, которую генератор не смог расставить полностью.</summary>
public class GeneratedLessonFailureDto
{
    public int DisciplineId { get; set; }
    public string Discipline { get; set; } = string.Empty;
    public int RequiredLessons { get; set; }
    public int PlacedLessons { get; set; }
    public string Reason { get; set; } = string.Empty;

    public string Summary =>
        $"{Discipline} — поставлено {PlacedLessons} из {RequiredLessons} уроков ({Reason})";
}

/// <summary>Результат генерации черновика.</summary>
public class ScheduleDraftDto
{
    public int GroupId { get; set; }
    public string GroupNumber { get; set; } = string.Empty;
    public int SemesterNumber { get; set; }
    public bool HasPlan { get; set; }
    public int? CurriculumId { get; set; }
    public string? CurriculumName { get; set; }
    public string? Message { get; set; }
    public string WeekStart { get; set; } = string.Empty;
    public List<GeneratedLessonDto> GeneratedLessons { get; set; } = new();
    public List<GeneratedLessonFailureDto> FailedLessons { get; set; } = new();
}

/// <summary>Результат запроса генерации: черновик или текст ошибки.</summary>
public class ScheduleDraftResult
{
    public bool Success { get; init; }
    public ScheduleDraftDto? Draft { get; init; }
    public string? Error { get; init; }

    public static ScheduleDraftResult Ok(ScheduleDraftDto draft) =>
        new() { Success = true, Draft = draft };

    public static ScheduleDraftResult Fail(string error) =>
        new() { Success = false, Error = error };
}
