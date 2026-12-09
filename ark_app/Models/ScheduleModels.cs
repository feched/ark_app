using System;
using System.Collections.Generic;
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
    public string CorpusName { get; set; } = string.Empty;
    public int SemesterNumber { get; set; }
    public bool IsReplacement { get; set; }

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
    public string ShortName { get; set; } = string.Empty;
    public DateTime YearAdmission { get; set; }
    public string CourseName { get; set; } = string.Empty;
    public List<ScheduleEntryDto> Entries { get; set; } = new();

    /// <summary>Короткое обозначение для общего расписания: «102».</summary>
    public string ShortDisplayName => NumberGroup;

    /// <summary>Полное обозначение для методиста: «102 РУПО-26».</summary>
    public string DisplayName
    {
        get
        {
            if (YearAdmission == default)
                return NumberGroup;

            var year = (YearAdmission.Year % 100).ToString("00");
            return string.IsNullOrWhiteSpace(ShortName)
                ? $"{NumberGroup}-{year}"
                : $"{NumberGroup} {ShortName}-{year}";
        }
    }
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
}

public class TeacherDisciplineItemDto
{
    public int DisciplineId { get; set; }
    public string Discipline { get; set; } = string.Empty;
    public List<string> Groups { get; set; } = new();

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
    public int DayOfWeek { get; set; }
    public int LessonId { get; set; }
    public int GroupId { get; set; }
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
}

public class ScheduleCurriculumDisciplineDto
{
    public int DisciplineId { get; set; }
    public string DisciplineName { get; set; } = string.Empty;
    public int Planned { get; set; }
    public int Scheduled { get; set; }
    public int Remaining { get; set; }
    public int LessonsScheduled { get; set; }
    public int LessonsRemaining { get; set; }
}

public class ScheduleCurriculumDto
{
    public bool HasPlan { get; set; }
    public int? CurriculumId { get; set; }
    public string? CurriculumName { get; set; }
    public int SemesterNumber { get; set; }
    public int HoursPerLesson { get; set; }
    public List<ScheduleCurriculumDisciplineDto> Disciplines { get; set; } = new();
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

    /// <summary>Некритичные замечания: урок сохранён, но есть перерасход часов.</summary>
    public List<string> Warnings { get; init; } = new();

    public static ScheduleSaveResult Ok(List<string>? warnings = null) =>
        new() { Success = true, Warnings = warnings ?? new List<string>() };

    public static ScheduleSaveResult Fail(string error, List<string>? conflicts = null) =>
        new() { Success = false, Error = error, Conflicts = conflicts ?? new List<string>() };
}

/// <summary>Успешный ответ сохранения урока: идентификатор и предупреждения.</summary>
public class ScheduleSaveResponse
{
    public List<string> Warnings { get; set; } = new();
}

/// <summary>Урок, предложенный генератором черновика.</summary>
public class GeneratedLessonDto
{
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
        $"{DayName}, {LessonNumber} урок — {Discipline}, ауд. {Cabinet}";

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
