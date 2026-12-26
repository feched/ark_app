namespace API_ARK.DTOs;

/// <summary>Статистика преподавателя по выбранной дисциплине (правка 9).</summary>
public sealed class TeacherDisciplineStatsDto
{
    public int TeacherId { get; set; }
    public int DisciplineId { get; set; }
    public string Discipline { get; set; } = string.Empty;

    /// <summary>Всего уроков дисциплины в расписании преподавателя.</summary>
    public int TotalLessons { get; set; }

    /// <summary>Прочитано уроков (дата урока не позже сегодняшней).</summary>
    public int CompletedLessons { get; set; }

    /// <summary>Часы: 1 урок = 1 академический час.</summary>
    public int TotalHours { get; set; }

    /// <summary>Прочитанные часы: 1 урок = 1 академический час.</summary>
    public int CompletedHours { get; set; }

    public List<string> Groups { get; set; } = new();
    public bool IsSubgrouped { get; set; }
    public List<TeacherLessonDateDto> Lessons { get; set; } = new();
}

/// <summary>Урок дисциплины в списке дат (правка 9).</summary>
public sealed class TeacherLessonDateDto
{
    public int EntryId { get; set; }
    public string Date { get; set; } = string.Empty;
    public int DayOfWeek { get; set; }
    public int LessonNumber { get; set; }
    public string TimeStart { get; set; } = string.Empty;
    public string TimeEnd { get; set; } = string.Empty;
    public string GroupNumber { get; set; } = string.Empty;
    public string SubgroupNumber { get; set; } = string.Empty;
    public string Cabinet { get; set; } = string.Empty;
    public string CorpusName { get; set; } = string.Empty;
    public string Discipline { get; set; } = string.Empty;
    public bool IsReplacement { get; set; }
    public string OriginalTeacher { get; set; } = string.Empty;
}

/// <summary>Годовая статистика преподавателя по датам (правка 11).</summary>
public sealed class TeacherYearStatsDto
{
    public int TeacherId { get; set; }
    public int Year { get; set; }
    public int TotalLessons { get; set; }
    public List<TeacherDayLessonCountDto> Days { get; set; } = new();
}

/// <summary>Количество уроков за одну дату (правка 11).</summary>
public sealed class TeacherDayLessonCountDto
{
    public string Date { get; set; } = string.Empty;
    public int LessonsCount { get; set; }
}
