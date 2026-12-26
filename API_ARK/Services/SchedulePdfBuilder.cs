using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using API_ARK.DTOs;
using SkiaSharp;

namespace API_ARK.Services;

/// <summary>
/// Формирует PDF общего расписания корпуса на один день (сетка
/// «уроки × группы»). Использует SkiaSharp с системным шрифтом,
/// поддерживающим кириллицу (Arial/Segoe UI и запасные варианты).
/// </summary>
public static class SchedulePdfBuilder
{
    private const float PageWidth = 842f;   // A4 альбомная, pt
    private const float PageHeight = 595f;
    private const float Margin = 26f;
    private const float LessonColumnWidth = 78f;
    private const int MaxGroupColumns = 6;

    private static readonly CultureInfo RuCulture = CultureInfo.GetCultureInfo("ru-RU");

    private static readonly string[] CyrillicFamilies =
    {
        "Arial", "Segoe UI", "Tahoma", "Calibri", "Verdana",
        "DejaVu Sans", "Liberation Sans", "Noto Sans"
    };

    public static byte[] Build(CorpusScheduleDto schedule, DateOnly date, string? groupNumber = null)
    {
        var groups = schedule.Groups ?? new List<CorpusScheduleGroupDto>();
        var lessons = (schedule.Lessons ?? new List<ScheduleLessonDto>())
            .Where(l => l.Number is >= 1 and <= 8)
            .OrderBy(l => l.Number)
            .ToList();

        // Если звонков нет или они неполные, дорисовываем строки 1–8, чтобы
        // сетка дня оставалась узнаваемой.
        if (lessons.Count == 0)
        {
            lessons = Enumerable.Range(1, 8)
                .Select(n => new ScheduleLessonDto { Number = n })
                .ToList();
        }

        var groupChunks = new List<List<CorpusScheduleGroupDto>>();
        if (groups.Count == 0)
        {
            groupChunks.Add(new List<CorpusScheduleGroupDto>());
        }
        else
        {
            for (var i = 0; i < groups.Count; i += MaxGroupColumns)
                groupChunks.Add(groups.Skip(i).Take(MaxGroupColumns).ToList());
        }

        using var stream = new MemoryStream();
        using (var document = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
        {
            Title = $"Расписание на {date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)}",
            Author = "EduCore",
            Creator = "EduCore",
            Producer = "EduCore (SkiaSharp)",
            Subject = schedule.CorpusName ?? string.Empty
        }))
        {
            var regular = ResolveTypeface(SKFontStyle.Normal);
            var bold = ResolveTypeface(SKFontStyle.Bold);

            // Сначала считаем раскладку всех страниц, чтобы корректно указать
            // «Стр. X из Y» и разложить длинные дни на несколько страниц.
            var pages = new List<PageLayout>();
            foreach (var chunk in groupChunks)
            {
                var rows = BuildRows(lessons, chunk, bold, regular);
                var firstPageRows = Paginate(rows, out var pageRows);
                pages.Add(new PageLayout(chunk, firstPageRows));
                pages.AddRange(pageRows.Select(r => new PageLayout(chunk, r)));
            }

            for (var pageIndex = 0; pageIndex < pages.Count; pageIndex++)
            {
                DrawPage(
                    document,
                    schedule,
                    date,
                    groupNumber,
                    pages[pageIndex],
                    regular,
                    bold,
                    pageIndex + 1,
                    pages.Count);
            }

            document.Close();
        }

        return stream.ToArray();
    }

    /// <summary>
    /// Разбивает строки уроков на страницы с учётом высоты строк.
    /// Возвращает строки первой страницы, остальные кладёт в <paramref name="extraPages"/>.
    /// </summary>
    private static List<RowLayout> Paginate(
        List<RowLayout> rows,
        out List<List<RowLayout>> extraPages)
    {
        extraPages = new List<List<RowLayout>>();
        const float tableHeaderTop = 86f;
        const float tableHeaderHeight = 26f;
        const float footerReserve = 24f;
        var maxBottom = PageHeight - Margin - footerReserve;
        var available = maxBottom - (tableHeaderTop + tableHeaderHeight);

        var first = new List<RowLayout>();
        var current = first;
        var used = 0f;

        foreach (var row in rows)
        {
            if (used + row.Height > available && current.Count > 0)
            {
                current = new List<RowLayout>();
                extraPages.Add(current);
                used = 0f;
            }

            current.Add(row);
            used += row.Height;
        }

        if (first.Count == 0 && extraPages.Count > 0)
        {
            extraPages.RemoveAt(extraPages.Count - 1);
        }

        return first;
    }

    private static List<RowLayout> BuildRows(
        List<ScheduleLessonDto> lessons,
        List<CorpusScheduleGroupDto> groups,
        SKTypeface bold,
        SKTypeface regular)
    {
        using var disciplineFont = new SKFont(bold, 8.5f);
        using var teacherFont = new SKFont(regular, 7.5f);
        using var cabinetFont = new SKFont(regular, 7.5f);
        using var assistantFont = new SKFont(regular, 7f);
        using var measurePaint = new SKPaint { IsAntialias = true };

        var availableWidth = PageWidth - 2 * Margin - LessonColumnWidth;
        var columnCount = Math.Max(1, groups.Count);
        var columnWidth = availableWidth / columnCount;
        var textWidth = Math.Max(24f, columnWidth - 10f);

        var rows = new List<RowLayout>();
        foreach (var lesson in lessons)
        {
            var cells = new List<CellLayout>();
            var maxLines = 1;

            foreach (var group in groups)
            {
                var entries = (group.Entries ?? new List<ScheduleEntryDto>())
                    .Where(e => e.LessonNumber == lesson.Number)
                    .OrderBy(e => e.SubgroupId ?? int.MaxValue)
                    .ThenBy(e => e.Id)
                    .ToList();

                var cell = new CellLayout();
                foreach (var entry in entries)
                {
                    var discipline = entry.IsSpecial
                        ? $"{entry.Letter} · {entry.SpecialLabel}".Trim(' ', '·')
                        : string.IsNullOrWhiteSpace(entry.SubgroupNumber)
                            ? entry.Discipline
                            : $"{entry.Discipline} (Подгруппа {entry.SubgroupNumber})";

                    cell.DisciplineLines = WrapText(disciplineFont, discipline, textWidth, 3, measurePaint);
                    var teacher = entry.IsReplacement && !string.IsNullOrWhiteSpace(entry.ReplacementTeacher)
                        ? $"{entry.ReplacementTeacher} (замена)"
                        : entry.Teacher;
                    cell.Teacher = Truncate(teacherFont, teacher, textWidth, measurePaint);

                    var cabinet = string.IsNullOrWhiteSpace(entry.Cabinet)
                        ? string.Empty
                        : $"Ауд. {entry.Cabinet}";
                    var assistants = entry.Assistants is { Count: > 0 }
                        ? $"Ассистенты: {string.Join(", ", entry.Assistants)}"
                        : string.Empty;
                    if (!string.IsNullOrWhiteSpace(cabinet) && !string.IsNullOrWhiteSpace(assistants))
                        cabinet += " · ";
                    cell.CabinetLine = Truncate(cabinetFont, cabinet + assistants, textWidth, measurePaint);

                    maxLines = Math.Max(
                        maxLines,
                        cell.DisciplineLines.Count + (string.IsNullOrWhiteSpace(cell.Teacher) ? 0 : 1) +
                        (string.IsNullOrWhiteSpace(cell.CabinetLine) ? 0 : 1));
                }

                cells.Add(cell);
            }

            var height = Math.Max(38f, 10f + maxLines * 10.6f);
            rows.Add(new RowLayout
            {
                Lesson = lesson,
                Cells = cells,
                Height = height
            });
        }

        return rows;
    }

    private static void DrawPage(
        SKDocument document,
        CorpusScheduleDto schedule,
        DateOnly date,
        string? groupNumber,
        PageLayout layout,
        SKTypeface regular,
        SKTypeface bold,
        int pageNumber,
        int pageCount)
    {
        using var canvas = document.BeginPage(PageWidth, PageHeight);
        canvas.Clear(SKColors.White);

        using var ink = new SKPaint { Color = SKColor.Parse("#1F2D2B"), IsAntialias = true };
        using var muted = new SKPaint { Color = SKColor.Parse("#6B7B78"), IsAntialias = true };
        using var teal = new SKPaint { Color = SKColor.Parse("#0F7C6B"), IsAntialias = true };
        using var line = new SKPaint
        {
            Color = SKColor.Parse("#D6E4E0"),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 0.75f,
            IsAntialias = true
        };
        using var headerFill = new SKPaint { Color = SKColor.Parse("#F0F6F4"), Style = SKPaintStyle.Fill };

        using var titleFont = new SKFont(bold, 18f);
        using var subtitleFont = new SKFont(regular, 10.5f);
        using var smallFont = new SKFont(regular, 8.5f);
        using var headerFont = new SKFont(bold, 9f);
        using var lessonFont = new SKFont(bold, 12f);
        using var timeFont = new SKFont(regular, 7f);
        using var disciplineFont = new SKFont(bold, 8.5f);
        using var teacherFont = new SKFont(regular, 7.5f);
        using var cabinetFont = new SKFont(regular, 7.5f);
        using var footerFont = new SKFont(regular, 7.5f);

        var dateText = FormatRussianDate(date);

        // Заголовок
        canvas.DrawText("Общее расписание", Margin, 40f, titleFont, ink);
        var subtitle = string.IsNullOrWhiteSpace(schedule.CorpusName)
            ? dateText
            : $"{schedule.CorpusName} · {dateText}";
        canvas.DrawText(subtitle, Margin, 58f, subtitleFont, muted);

        var groupLabel = string.IsNullOrWhiteSpace(groupNumber)
            ? "Все группы"
            : $"Группа {groupNumber}";
        var groupLabelWidth = smallFont.MeasureText(groupLabel, muted);
        canvas.DrawText(groupLabel, PageWidth - Margin - groupLabelWidth, 40f, smallFont, ink);

        var pageLabel = $"Стр. {pageNumber} из {pageCount}";
        var pageLabelWidth = smallFont.MeasureText(pageLabel, muted);
        canvas.DrawText(pageLabel, PageWidth - Margin - pageLabelWidth, 57f, smallFont, muted);

        const float tableHeaderTop = 86f;
        const float tableHeaderHeight = 26f;
        var tableLeft = Margin;
        var tableRight = PageWidth - Margin;
        var groups = layout.Groups;
        var columnCount = Math.Max(1, groups.Count);
        var groupAreaWidth = tableRight - tableLeft - LessonColumnWidth;
        var columnWidth = groups.Count == 0
            ? groupAreaWidth
            : groupAreaWidth / columnCount;

        // Шапка таблицы
        canvas.DrawRect(new SKRect(tableLeft, tableHeaderTop, tableRight, tableHeaderTop + tableHeaderHeight), headerFill);
        canvas.DrawLine(tableLeft, tableHeaderTop, tableRight, tableHeaderTop, line);
        canvas.DrawLine(tableLeft, tableHeaderTop + tableHeaderHeight, tableRight, tableHeaderTop + tableHeaderHeight, line);
        canvas.DrawLine(tableLeft, tableHeaderTop, tableLeft, tableHeaderTop + tableHeaderHeight, line);
        canvas.DrawLine(tableLeft + LessonColumnWidth, tableHeaderTop, tableLeft + LessonColumnWidth, tableHeaderTop + tableHeaderHeight, line);

        canvas.DrawText("УРОК", tableLeft + 8f, tableHeaderTop + 16f, headerFont, muted);

        if (groups.Count == 0)
        {
            canvas.DrawText("Нет групп", tableLeft + LessonColumnWidth + 8f, tableHeaderTop + 16f, headerFont, muted);
        }
        else
        {
            for (var i = 0; i < groups.Count; i++)
            {
                var x = tableLeft + LessonColumnWidth + i * columnWidth;
                if (i > 0)
                    canvas.DrawLine(x, tableHeaderTop, x, tableHeaderTop + tableHeaderHeight, line);

                var group = groups[i];
                var header = string.IsNullOrWhiteSpace(group.CourseName)
                    ? group.NumberGroup
                    : $"{group.NumberGroup} · {group.CourseName}";
                header = Truncate(headerFont, header, columnWidth - 12f, ink);
                canvas.DrawText(header, x + 6f, tableHeaderTop + 16f, headerFont, ink);
            }
        }

        var y = tableHeaderTop + tableHeaderHeight;

        if (layout.Rows.Count == 0)
        {
            canvas.DrawText(
                "На этот день занятий нет",
                tableLeft + 10f,
                y + 28f,
                subtitleFont,
                muted);
        }

        foreach (var row in layout.Rows)
        {
            var rowTop = y;
            var rowBottom = y + row.Height;

            // Вертикальные разделители и содержимое ячеек.
            canvas.DrawLine(tableLeft, rowTop, tableLeft, rowBottom, line);
            canvas.DrawLine(tableLeft + LessonColumnWidth, rowTop, tableLeft + LessonColumnWidth, rowBottom, line);
            canvas.DrawLine(tableRight, rowTop, tableRight, rowBottom, line);

            // Номер урока и время.
            canvas.DrawText(row.Lesson.Number.ToString(CultureInfo.InvariantCulture), tableLeft + 8f, rowTop + 17f, lessonFont, teal);
            if (!string.IsNullOrWhiteSpace(row.Lesson.TimeStart) || !string.IsNullOrWhiteSpace(row.Lesson.TimeEnd))
            {
                var time = $"{row.Lesson.TimeStart}–{row.Lesson.TimeEnd}";
                canvas.DrawText(Truncate(timeFont, time, LessonColumnWidth - 8f, muted), tableLeft + 8f, rowTop + 29f, timeFont, muted);
            }

            for (var i = 0; i < groups.Count && i < row.Cells.Count; i++)
            {
                var x = tableLeft + LessonColumnWidth + i * columnWidth;

                if (i > 0)
                    canvas.DrawLine(x, rowTop, x, rowBottom, line);

                var cell = row.Cells[i];
                var textY = rowTop + 13f;

                foreach (var disciplineLine in cell.DisciplineLines)
                {
                    canvas.DrawText(disciplineLine, x + 5f, textY, disciplineFont, ink);
                    textY += 10.2f;
                }

                if (!string.IsNullOrWhiteSpace(cell.Teacher))
                {
                    canvas.DrawText(cell.Teacher, x + 5f, textY, teacherFont, muted);
                    textY += 9.6f;
                }

                if (!string.IsNullOrWhiteSpace(cell.CabinetLine))
                    canvas.DrawText(cell.CabinetLine, x + 5f, textY, cabinetFont, teal);
            }

            canvas.DrawLine(tableLeft, rowBottom, tableRight, rowBottom, line);
            y = rowBottom;
        }

        // Нижний колонтитул
        var footer = $"Сформировано: {DateTime.Now.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)} · EduCore";
        canvas.DrawText(footer, Margin, PageHeight - 16f, footerFont, muted);
        canvas.DrawText(groupLabel, PageWidth - Margin - smallFont.MeasureText(groupLabel, muted), PageHeight - 16f, footerFont, muted);

        document.EndPage();
    }

    private static string FormatRussianDate(DateOnly date)
    {
        var dt = date.ToDateTime(TimeOnly.MinValue);
        var text = dt.ToString("dddd, d MMMM yyyy", RuCulture);
        return char.ToUpper(text[0], RuCulture) + text[1..];
    }

    private static SKTypeface ResolveTypeface(SKFontStyle style)
    {
        foreach (var family in CyrillicFamilies)
        {
            var candidate = SKTypeface.FromFamilyName(family, style);
            if (candidate is not null && SupportsCyrillic(candidate))
                return candidate;
        }

        var matched = SKFontManager.Default.MatchCharacter('Я');
        if (matched is not null)
        {
            var styled = SKTypeface.FromFamilyName(matched.FamilyName, style);
            return styled ?? matched;
        }

        return SKTypeface.Default;
    }

#pragma warning disable CS0618 // GetGlyph помечен устаревшим, но остаётся доступным.
    private static bool SupportsCyrillic(SKTypeface typeface) =>
        typeface.GetGlyph('Я') != 0 && typeface.GetGlyph('Р') != 0;
#pragma warning restore CS0618

    private static string Truncate(SKFont font, string text, float maxWidth, SKPaint paint)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        if (font.MeasureText(text, paint) <= maxWidth)
            return text;

        const string ellipsis = "…";
        var result = text;
        while (result.Length > 1 && font.MeasureText(result + ellipsis, paint) > maxWidth)
            result = result[..^1];

        return result + ellipsis;
    }

    private static List<string> WrapText(
        SKFont font,
        string? text,
        float maxWidth,
        int maxLines,
        SKPaint paint)
    {
        var lines = new List<string>();
        if (string.IsNullOrWhiteSpace(text))
            return lines;

        foreach (var paragraph in text.Replace("\r", string.Empty).Split('\n'))
        {
            var words = paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var current = string.Empty;

            foreach (var word in words)
            {
                var candidate = current.Length == 0 ? word : $"{current} {word}";
                if (font.MeasureText(candidate, paint) <= maxWidth)
                {
                    current = candidate;
                    continue;
                }

                if (current.Length > 0)
                {
                    lines.Add(current);
                    current = string.Empty;
                    if (lines.Count >= maxLines)
                        break;
                }

                // Слово шире колонки — режем по символам.
                if (font.MeasureText(word, paint) > maxWidth)
                {
                    var part = string.Empty;
                    foreach (var ch in word)
                    {
                        var next = part + ch;
                        if (font.MeasureText(next, paint) > maxWidth && part.Length > 0)
                        {
                            lines.Add(part);
                            part = ch.ToString();
                            if (lines.Count >= maxLines)
                                break;
                        }
                        else
                        {
                            part = next;
                        }
                    }

                    if (lines.Count >= maxLines)
                        break;
                    current = part;
                }
                else
                {
                    current = word;
                }
            }

            if (lines.Count >= maxLines)
                break;
            if (current.Length > 0)
                lines.Add(current);
        }

        if (lines.Count > maxLines)
            lines.RemoveRange(maxLines, lines.Count - maxLines);

        return lines;
    }

    private sealed class RowLayout
    {
        public ScheduleLessonDto Lesson { get; init; } = new();
        public List<CellLayout> Cells { get; init; } = new();
        public float Height { get; init; }
    }

    private sealed class CellLayout
    {
        public List<string> DisciplineLines { get; set; } = new();
        public string Teacher { get; set; } = string.Empty;
        public string CabinetLine { get; set; } = string.Empty;
    }

    private sealed class PageLayout
    {
        public PageLayout(List<CorpusScheduleGroupDto> groups, List<RowLayout> rows)
        {
            Groups = groups;
            Rows = rows;
        }

        public List<CorpusScheduleGroupDto> Groups { get; }
        public List<RowLayout> Rows { get; }
    }
}
