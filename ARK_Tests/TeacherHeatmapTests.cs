using ark_app.Models;

namespace ARK_Tests;

public class TeacherHeatmapTests
{
    [Fact]
    public void Palette_HasNineDistinctColors_ForZeroToEightLessons()
    {
        Assert.Equal(9, TeacherHeatmapColors.Palette.Count);

        var colors = Enumerable.Range(0, 9)
            .Select(TeacherHeatmapColors.ColorFor)
            .ToList();

        Assert.Equal(9, colors.Distinct().Count());
        Assert.Equal(colors[0], TeacherHeatmapColors.ColorFor(0));
        Assert.Equal(colors[8], TeacherHeatmapColors.ColorFor(8));
    }

    [Fact]
    public void ColorFor_ClampsCountsAboveEightAndNegativeCounts()
    {
        var dark = TeacherHeatmapColors.ColorFor(8);
        var empty = TeacherHeatmapColors.ColorFor(0);

        Assert.Equal(dark, TeacherHeatmapColors.ColorFor(9));
        Assert.Equal(dark, TeacherHeatmapColors.ColorFor(100));
        Assert.Equal(empty, TeacherHeatmapColors.ColorFor(-3));
    }

    [Fact]
    public void Legend_HasNineItems_WithZeroToEightPlusLabels()
    {
        var legend = TeacherHeatmapColors.CreateLegend();

        Assert.Equal(9, legend.Count);
        Assert.Equal("0", legend[0].Label);
        Assert.Equal("8+", legend[8].Label);
        Assert.Equal(TeacherHeatmapColors.ColorFor(4), legend[4].Color);
    }

    [Fact]
    public void Builder_BuildsGitHubStyleGrid_ForWholeYear()
    {
        var layout = TeacherHeatmapBuilder.Build(
            2026,
            new[]
            {
                new TeacherDayLessonCountDto { Date = "2026-01-01", LessonsCount = 2 },
                new TeacherDayLessonCountDto { Date = "2026-01-02", LessonsCount = 8 },
                new TeacherDayLessonCountDto { Date = "2026-01-03", LessonsCount = 12 },
                new TeacherDayLessonCountDto { Date = "2025-12-31", LessonsCount = 5 }, // чужой год
                new TeacherDayLessonCountDto { Date = "not-a-date", LessonsCount = 1 }
            },
            new DateTime(2026, 6, 1));

        Assert.Equal(2026, layout.Year);
        Assert.Equal(53, layout.Weeks.Count);
        Assert.All(layout.Weeks, week => Assert.Equal(7, week.Days.Count));
        Assert.Equal(2 + 8 + 12, layout.TotalLessons);
        Assert.Equal(12, layout.MaxLessonsInDay);

        // 1 января 2026 — четверг; неделя начинается с понедельника 29.12.2025.
        var firstWeek = layout.Weeks[0];
        Assert.Equal(new DateOnly(2025, 12, 29), firstWeek.Days[0].Date);
        Assert.True(firstWeek.Days[0].IsOutsideYear);
        Assert.True(firstWeek.Days[1].IsOutsideYear);
        Assert.True(firstWeek.Days[2].IsOutsideYear);
        Assert.Equal(new DateOnly(2026, 1, 1), firstWeek.Days[3].Date);
        Assert.False(firstWeek.Days[3].IsOutsideYear);
        Assert.Equal("Янв", firstWeek.MonthLabel);

        var jan1 = firstWeek.Days[3];
        Assert.Equal(2, jan1.LessonCount);
        Assert.Equal(TeacherHeatmapColors.ColorFor(2), jan1.Color);
        Assert.Contains("1 января 2026", jan1.Tooltip);
        Assert.Contains("2 урока", jan1.Tooltip);

        var jan2 = firstWeek.Days[4];
        Assert.Equal(TeacherHeatmapColors.ColorFor(8), jan2.Color);

        var jan3 = firstWeek.Days[5];
        Assert.Equal(TeacherHeatmapColors.ColorFor(8), jan3.Color);

        // Пустой день внутри года — цвет №0 и корректная подсказка.
        var jan4 = firstWeek.Days[6];
        Assert.Equal(0, jan4.LessonCount);
        Assert.Equal(TeacherHeatmapColors.ColorFor(0), jan4.Color);
        Assert.Contains("0 уроков", jan4.Tooltip);

        // Подписи всех 12 месяцев присутствуют ровно по одному разу.
        var labels = layout.Weeks
            .Where(w => !string.IsNullOrEmpty(w.MonthLabel))
            .Select(w => w.MonthLabel)
            .ToList();
        Assert.Equal(12, labels.Count);
        Assert.Equal(12, labels.Distinct().Count());
        Assert.Equal(
            new[] { "Янв", "Фев", "Мар", "Апр", "Май", "Июн", "Июл", "Авг", "Сен", "Окт", "Ноя", "Дек" },
            labels);
    }

    [Fact]
    public void Builder_MarksFutureDays_AndExcludesDaysOutsideYear()
    {
        var layout = TeacherHeatmapBuilder.Build(
            2026,
            Array.Empty<TeacherDayLessonCountDto>(),
            new DateTime(2026, 6, 15));

        var allDays = layout.Weeks.SelectMany(w => w.Days).ToList();
        var future = allDays.Single(d => d.Date == new DateOnly(2026, 12, 31));
        Assert.True(future.IsFuture);

        var past = allDays.Single(d => d.Date == new DateOnly(2026, 6, 15));
        Assert.False(past.IsFuture);

        // Дни других лет не считаются и не имеют подсказки/цвета.
        var outside = allDays.First(d => d.IsOutsideYear);
        Assert.Equal(0, outside.LessonCount);
        Assert.Equal(string.Empty, outside.Tooltip);
        Assert.Equal("#00000000", outside.Color);
    }

    [Fact]
    public void Builder_HandlesEmptyData_WithoutErrors()
    {
        var layout = TeacherHeatmapBuilder.Build(
            2024, // високосный год
            null,
            new DateTime(2025, 1, 1));

        Assert.Equal(0, layout.TotalLessons);
        Assert.NotEmpty(layout.Weeks);
        Assert.All(layout.Weeks, w => Assert.Equal(7, w.Days.Count));
        Assert.Contains(layout.Weeks.SelectMany(w => w.Days), d => d.Date == new DateOnly(2024, 2, 29));
        Assert.Equal(7, TeacherHeatmapBuilder.DayRowLabels.Count);
    }
}
