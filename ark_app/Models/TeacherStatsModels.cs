using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ark_app.Models;

/// <summary>Статистика преподавателя по одной дисциплине (правка 9).</summary>
public class TeacherDisciplineStatsDto
{
    public int TeacherId { get; set; }
    public int DisciplineId { get; set; }
    public string Discipline { get; set; } = string.Empty;
    public int TotalLessons { get; set; }
    public int CompletedLessons { get; set; }
    public int TotalHours { get; set; }
    public int CompletedHours { get; set; }
    public List<string> Groups { get; set; } = new();
    public bool IsSubgrouped { get; set; }
    public List<TeacherLessonDateDto> Lessons { get; set; } = new();

    public string CompletedHoursText => $"{CompletedHours} ч.";
    public string TotalHoursText => $"{TotalHours} ч.";
    public string GroupsLine => Groups.Count == 0
        ? "Группы не закреплены"
        : $"Группы: {string.Join(", ", Groups)}";
}

/// <summary>Один урок дисциплины с датой, парой, группой и кабинетом.</summary>
public class TeacherLessonDateDto
{
    private static readonly CultureInfo RuCulture = CultureInfo.GetCultureInfo("ru-RU");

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

    public string DateText
    {
        get
        {
            if (!DateTime.TryParseExact(Date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var parsed))
                return Date;
            var weekday = Capitalize(parsed.ToString("dddd", RuCulture));
            return $"{weekday}, {parsed.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)}";
        }
    }

    public string PairLabel => LessonNumber > 0 ? $"{LessonNumber} пара" : string.Empty;

    public string TimeRange => string.IsNullOrWhiteSpace(TimeEnd)
        ? TimeStart
        : $"{TimeStart}–{TimeEnd}";

    public string GroupLabel
    {
        get
        {
            if (string.IsNullOrWhiteSpace(GroupNumber))
                return "Группа не указана";
            return string.IsNullOrWhiteSpace(SubgroupNumber)
                ? $"Группа {GroupNumber}"
                : $"Группа {GroupNumber} · подгруппа {SubgroupNumber}";
        }
    }

    public string CabinetLabel
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Cabinet))
                return "Аудитория не указана";
            return string.IsNullOrWhiteSpace(CorpusName)
                ? $"Ауд. {Cabinet}"
                : $"Ауд. {Cabinet} · {CorpusName}";
        }
    }

    public bool HasReplacement => IsReplacement;
    public string ReplacementLine => IsReplacement
        ? (string.IsNullOrWhiteSpace(OriginalTeacher)
            ? "Замена"
            : $"Замена вместо: {OriginalTeacher}")
        : string.Empty;

    private static string Capitalize(string text) =>
        string.IsNullOrEmpty(text) ? text : char.ToUpper(text[0], RuCulture) + text[1..];
}

/// <summary>Годовая статистика преподавателя для тепловой карты (правка 11).</summary>
public class TeacherYearStatsDto
{
    public int TeacherId { get; set; }
    public int Year { get; set; }
    public int TotalLessons { get; set; }
    public List<TeacherDayLessonCountDto> Days { get; set; } = new();
}

/// <summary>Количество уроков преподавателя за одну дату.</summary>
public class TeacherDayLessonCountDto
{
    public string Date { get; set; } = string.Empty;
    public int LessonsCount { get; set; }
}

/// <summary>
/// Палитра годовой тепловой карты: 9 цветов для 0..8 уроков в день
/// (светлый → тёмно-бирюзовый).
/// </summary>
public static class TeacherHeatmapColors
{
    public const int MaxLessonsPerDay = 8;

    public static readonly IReadOnlyList<string> Palette = new[]
    {
        "#EBEDF0", // 0 уроков — пустой день
        "#D7F0EA",
        "#B5E4D9",
        "#8FD7C7",
        "#69C7B3",
        "#45B59E",
        "#2A9E88",
        "#187F6D",
        "#0B5F54"  // 8 и более уроков
    };

    public static string ColorFor(int lessonCount) =>
        Palette[Math.Clamp(lessonCount, 0, MaxLessonsPerDay)];

    public static IReadOnlyList<TeacherHeatmapLegendItem> CreateLegend()
    {
        var items = new List<TeacherHeatmapLegendItem>(Palette.Count);
        for (var i = 0; i < Palette.Count; i++)
        {
            items.Add(new TeacherHeatmapLegendItem
            {
                Color = Palette[i],
                Label = i == MaxLessonsPerDay ? $"{MaxLessonsPerDay}+" : i.ToString(CultureInfo.InvariantCulture)
            });
        }
        return items;
    }
}

public sealed class TeacherHeatmapLegendItem
{
    public string Color { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
}

/// <summary>Клетка тепловой карты — один день года.</summary>
public sealed class TeacherHeatmapDay
{
    public DateOnly Date { get; init; }
    public int LessonCount { get; init; }
    public string Color { get; init; } = TeacherHeatmapColors.ColorFor(0);
    public string Tooltip { get; init; } = string.Empty;
    public bool IsOutsideYear { get; init; }
    public bool IsFuture { get; init; }
}

/// <summary>Колонка тепловой карты — одна неделя (7 дней, Пн–Вс).</summary>
public sealed class TeacherHeatmapWeek
{
    public int WeekIndex { get; init; }
    public string MonthLabel { get; init; } = string.Empty;
    public IReadOnlyList<TeacherHeatmapDay> Days { get; init; } = Array.Empty<TeacherHeatmapDay>();
}

/// <summary>Результат раскладки годовой тепловой карты.</summary>
public sealed class TeacherHeatmapLayout
{
    public int Year { get; init; }
    public IReadOnlyList<TeacherHeatmapWeek> Weeks { get; init; } = Array.Empty<TeacherHeatmapWeek>();
    public int TotalLessons { get; init; }
    public int MaxLessonsInDay { get; init; }
}

/// <summary>
/// Чистая (не зависящая от UI) раскладка годовой тепловой карты в стиле
/// GitHub: колонки — недели, строки — дни недели (Пн–Вс).
/// </summary>
public static class TeacherHeatmapBuilder
{
    private static readonly CultureInfo RuCulture = CultureInfo.GetCultureInfo("ru-RU");
    private static readonly string[] MonthLabels =
    {
        "Янв", "Фев", "Мар", "Апр", "Май", "Июн",
        "Июл", "Авг", "Сен", "Окт", "Ноя", "Дек"
    };

    public static readonly IReadOnlyList<string> DayRowLabels = new[]
    {
        "Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Вс"
    };

    public static TeacherHeatmapLayout Build(
        int year,
        IEnumerable<TeacherDayLessonCountDto>? days,
        DateTime today)
    {
        var counts = new Dictionary<DateOnly, int>();
        if (days is not null)
        {
            foreach (var day in days)
            {
                if (day is null || string.IsNullOrWhiteSpace(day.Date))
                    continue;

                if (!DateTime.TryParseExact(day.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var parsed))
                    continue;

                if (parsed.Year != year)
                    continue;

                var date = DateOnly.FromDateTime(parsed);
                counts[date] = Math.Max(0, day.LessonsCount);
            }
        }

        var todayDate = DateOnly.FromDateTime(today);
        var startOfYear = new DateOnly(year, 1, 1);
        var endOfYear = new DateOnly(year, 12, 31);
        var firstWeekStart = StartOfWeekMonday(startOfYear);
        var lastWeekStart = StartOfWeekMonday(endOfYear);

        var weeks = new List<TeacherHeatmapWeek>();
        var weekIndex = 0;
        var totalLessons = 0;
        var maxLessons = 0;

        for (var weekStart = firstWeekStart; weekStart <= lastWeekStart; weekStart = weekStart.AddDays(7))
        {
            var cells = new List<TeacherHeatmapDay>(7);
            string monthLabel = string.Empty;

            for (var offset = 0; offset < 7; offset++)
            {
                var date = weekStart.AddDays(offset);
                var outside = date.Year != year;
                if (!outside && date.Day == 1)
                    monthLabel = MonthLabels[date.Month - 1];

                if (outside)
                {
                    cells.Add(new TeacherHeatmapDay
                    {
                        Date = date,
                        LessonCount = 0,
                        Color = "#00000000",
                        Tooltip = string.Empty,
                        IsOutsideYear = true,
                        IsFuture = date > todayDate
                    });
                    continue;
                }

                var count = counts.TryGetValue(date, out var value) ? value : 0;
                totalLessons += count;
                if (count > maxLessons)
                    maxLessons = count;

                var tooltip = $"{date.ToString("d MMMM yyyy", RuCulture)} · " +
                              $"{count} {Plural(count, "урок", "урока", "уроков")}";

                cells.Add(new TeacherHeatmapDay
                {
                    Date = date,
                    LessonCount = count,
                    Color = TeacherHeatmapColors.ColorFor(count),
                    Tooltip = tooltip,
                    IsOutsideYear = false,
                    IsFuture = date > todayDate
                });
            }

            weeks.Add(new TeacherHeatmapWeek
            {
                WeekIndex = weekIndex++,
                MonthLabel = monthLabel,
                Days = cells
            });
        }

        return new TeacherHeatmapLayout
        {
            Year = year,
            Weeks = weeks,
            TotalLessons = totalLessons,
            MaxLessonsInDay = maxLessons
        };
    }

    private static DateOnly StartOfWeekMonday(DateOnly date)
    {
        var offset = ((int)date.DayOfWeek + 6) % 7; // понедельник = 0
        return date.AddDays(-offset);
    }

    private static string Plural(int count, string one, string few, string many)
    {
        var mod100 = Math.Abs(count) % 100;
        if (mod100 is >= 11 and <= 14)
            return many;

        return (Math.Abs(count) % 10) switch
        {
            1 => one,
            2 or 3 or 4 => few,
            _ => many
        };
    }
}
