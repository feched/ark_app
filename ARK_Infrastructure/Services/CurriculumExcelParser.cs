using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;

namespace ARK_Infrastructure.Services;

/// <summary>Строка предпросмотра импорта учебного плана.</summary>
public sealed class CurriculumImportRow
{
    public int RowNumber { get; set; }
    public string Index { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public List<CurriculumImportSemesterHours> SemesterHours { get; set; } = new();
    public bool IsRecognized { get; set; }
    public string? Message { get; set; }

    public int TotalHours => SemesterHours.Sum(load => load.Hours);
}

public sealed class CurriculumImportSemesterHours
{
    public int SemesterNumber { get; set; }
    public int Hours { get; set; }
}

/// <summary>Результат разбора Excel до сохранения в базу.</summary>
public sealed class CurriculumImportPreview
{
    public string FileName { get; set; } = string.Empty;
    public string SheetName { get; set; } = string.Empty;
    public int? CurriculumId { get; set; }
    public List<CurriculumImportRow> Rows { get; set; } = new();
    public List<string> Warnings { get; set; } = new();

    public int RecognizedCount => Rows.Count(row => row.IsRecognized);
    public int SkippedCount => Rows.Count(row => !row.IsRecognized);
}

public sealed class CurriculumExcelParseException : Exception
{
    public CurriculumExcelParseException(string message) : base(message)
    {
    }
}

/// <summary>
/// Разбирает учебный план из .xlsx: находит строку заголовка, индексы дисциплин,
/// наименования и часы по семестрам. Пустые строки и заголовки пропускаются.
/// </summary>
public sealed class CurriculumExcelParser
{
    private static readonly Regex IndexPattern = new(
        @"^[А-ЯЁA-Z]{1,8}\.\d{1,2}(?:\.\d{1,2})*$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex SemesterHeaderPattern = new(
        @"(?<!\d)(\d{1,2})\s*сем",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex NumberPattern = new(
        @"-?\d+(?:[.,]\d+)?",
        RegexOptions.Compiled);

    public CurriculumImportPreview Parse(Stream stream, string fileName, int? curriculumId = null)
    {
        if (stream is null || !stream.CanRead)
            throw new CurriculumExcelParseException("Не удалось прочитать файл Excel.");

        XLWorkbook workbook;
        try
        {
            workbook = new XLWorkbook(stream);
        }
        catch (Exception ex) when (ex is not CurriculumExcelParseException)
        {
            throw new CurriculumExcelParseException(
                "Файл не является корректной книгой Excel (.xlsx).");
        }

        using (workbook)
        {
            var errors = new List<string>();

            foreach (var worksheet in workbook.Worksheets)
            {
                if (!TryParseSheet(worksheet, fileName, curriculumId, out var preview, out var reason))
                {
                    if (!string.IsNullOrWhiteSpace(reason))
                        errors.Add($"Лист «{worksheet.Name}»: {reason}");
                    continue;
                }

                return preview!;
            }

            throw new CurriculumExcelParseException(errors.Count > 0
                ? string.Join(" ", errors)
                : "В файле не найден учебный план: не удалось определить строку заголовка и колонки семестров.");
        }
    }

    private static bool TryParseSheet(
        IXLWorksheet worksheet,
        string fileName,
        int? curriculumId,
        out CurriculumImportPreview? preview,
        out string? reason)
    {
        preview = null;
        reason = null;

        var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? 0;
        var lastColumn = worksheet.LastColumnUsed()?.ColumnNumber() ?? 0;
        if (lastRow == 0 || lastColumn == 0)
        {
            reason = "лист пуст";
            return false;
        }

        if (!TryFindHeader(worksheet, lastRow, lastColumn,
                out var headerRow, out var indexColumn, out var nameColumn, out var semesterColumns))
        {
            reason = "не найдены заголовки «Индекс», «Наименование» и семестры";
            return false;
        }

        var result = new CurriculumImportPreview
        {
            FileName = fileName,
            SheetName = worksheet.Name,
            CurriculumId = curriculumId
        };

        var seenIndexes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (semesterColumns.Count == 0)
        {
            reason = "не найдены колонки с часами по семестрам";
            return false;
        }

        for (var rowNumber = headerRow + 1; rowNumber <= lastRow; rowNumber++)
        {
            var rawIndex = ReadText(worksheet.Cell(rowNumber, indexColumn));
            var name = ReadText(worksheet.Cell(rowNumber, nameColumn));
            var loads = ReadSemesterHours(worksheet, rowNumber, semesterColumns);

            if (string.IsNullOrWhiteSpace(rawIndex) && string.IsNullOrWhiteSpace(name))
                continue;

            // Строки-заголовки внутри таблицы и итоговые строки не являются дисциплинами.
            if (IsHeaderLike(name) || IsTotalRow(name))
                continue;

            var validIndex = IsValidIndex(rawIndex);
            if (!validIndex && loads.Count == 0)
                continue;

            if (!validIndex)
            {
                AddUnrecognized(result, rowNumber, rawIndex, name, loads,
                    string.IsNullOrWhiteSpace(rawIndex)
                        ? "Не указан индекс дисциплины"
                        : $"Индекс «{rawIndex}» не распознан");
                continue;
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                AddUnrecognized(result, rowNumber, rawIndex, name, loads,
                    "Не указано наименование дисциплины");
                continue;
            }

            if (loads.Count == 0)
            {
                AddUnrecognized(result, rowNumber, rawIndex, name, loads,
                    "Не найдены часы по семестрам");
                continue;
            }

            if (!seenIndexes.Add(rawIndex))
            {
                AddUnrecognized(result, rowNumber, rawIndex, name, loads,
                    $"Индекс «{rawIndex}» уже встречался выше");
                continue;
            }

            result.Rows.Add(new CurriculumImportRow
            {
                RowNumber = rowNumber,
                Index = rawIndex,
                Name = name,
                SemesterHours = loads,
                IsRecognized = true
            });
        }

        if (result.SkippedCount > 0)
            result.Warnings.Add($"Не распознано строк: {result.SkippedCount}. Проверьте выделенные строки.");

        if (result.RecognizedCount == 0)
            result.Warnings.Add("В файле не найдено ни одной строки учебного плана.");

        preview = result;
        return true;
    }

    private static bool TryFindHeader(
        IXLWorksheet worksheet,
        int lastRow,
        int lastColumn,
        out int headerRow,
        out int indexColumn,
        out int nameColumn,
        out List<SemesterColumn> semesterColumns)
    {
        headerRow = 0;
        indexColumn = 0;
        nameColumn = 0;
        semesterColumns = new List<SemesterColumn>();

        var scanLimit = Math.Min(lastRow, 60);
        for (var rowNumber = 1; rowNumber <= scanLimit; rowNumber++)
        {
            var name = 0;
            var index = 0;

            for (var column = 1; column <= lastColumn; column++)
            {
                var text = ReadText(worksheet.Cell(rowNumber, column)).ToLowerInvariant();
                if (name == 0 && (text.Contains("наимен") || text.Contains("дисциплин")))
                    name = column;
                if (index == 0 && text.Contains("индекс"))
                    index = column;
            }

            if (name == 0)
                continue;

            var semesters = FindSemesterColumns(worksheet, rowNumber, lastColumn, name);
            if (semesters.Count == 0)
                continue;

            headerRow = rowNumber;
            nameColumn = name;
            indexColumn = index > 0 ? index : (name > 1 ? 1 : 0);
            semesterColumns = semesters;
            return indexColumn > 0;
        }

        return false;
    }

    private static List<SemesterColumn> FindSemesterColumns(
        IXLWorksheet worksheet,
        int headerRow,
        int lastColumn,
        int nameColumn)
    {
        var result = new List<SemesterColumn>();

        for (var column = nameColumn + 1; column <= lastColumn; column++)
        {
            var semester = 0;

            // Заголовок может занимать одну или две строки (например, «Семестры» и «1 2 3 ...»).
            for (var rowOffset = 0; rowOffset <= 2 && semester == 0; rowOffset++)
            {
                if (headerRow + rowOffset > worksheet.LastRowUsed()?.RowNumber())
                    break;

                var text = ReadText(worksheet.Cell(headerRow + rowOffset, column));
                if (string.IsNullOrWhiteSpace(text))
                    continue;

                var match = SemesterHeaderPattern.Match(text);
                if (match.Success &&
                    int.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, out var number) &&
                    number is >= 1 and <= 12)
                {
                    semester = number;
                }
            }

            if (semester > 0 && result.All(item => item.Semester != semester))
                result.Add(new SemesterColumn(column, semester));
        }

        return result.OrderBy(item => item.Semester).ToList();
    }

    private static List<CurriculumImportSemesterHours> ReadSemesterHours(
        IXLWorksheet worksheet,
        int rowNumber,
        IEnumerable<SemesterColumn> semesterColumns)
    {
        var result = new List<CurriculumImportSemesterHours>();

        foreach (var column in semesterColumns)
        {
            var hours = ReadHours(worksheet.Cell(rowNumber, column.Column));
            if (hours > 0)
            {
                result.Add(new CurriculumImportSemesterHours
                {
                    SemesterNumber = column.Semester,
                    Hours = hours
                });
            }
        }

        return result.OrderBy(load => load.SemesterNumber).ToList();
    }

    private static int ReadHours(IXLCell cell)
    {
        var text = ReadText(cell);
        if (string.IsNullOrWhiteSpace(text))
            return 0;

        text = text.Replace("\u00A0", string.Empty).Replace(" ", string.Empty);
        var match = NumberPattern.Match(text);
        if (!match.Success)
            return 0;

        var normalized = match.Value.Replace(',', '.');
        if (!decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.InvariantCulture, out var value))
            return 0;

        if (value <= 0)
            return 0;
        if (value > int.MaxValue)
            return int.MaxValue;

        return (int)Math.Round(value, MidpointRounding.AwayFromZero);
    }

    private static string ReadText(IXLCell cell)
    {
        if (cell.IsEmpty())
            return string.Empty;

        try
        {
            return (cell.CachedValue.ToString() ?? string.Empty).Trim();
        }
        catch
        {
            return string.Empty;
        }
    }

    private static bool IsValidIndex(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        return IndexPattern.IsMatch(value.Trim());
    }

    private static bool IsHeaderLike(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var normalized = value.Trim().ToLowerInvariant();
        return normalized.Contains("семестр") ||
               normalized.Contains("недел") ||
               normalized.Contains("наименование") ||
               normalized.Contains("индекс") ||
               normalized.Contains("часов");
    }

    private static bool IsTotalRow(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var normalized = value.Trim().ToLowerInvariant();
        return normalized.StartsWith("итого", StringComparison.Ordinal) ||
               normalized.StartsWith("всего", StringComparison.Ordinal) ||
               normalized.StartsWith("в том числе", StringComparison.Ordinal);
    }

    private static void AddUnrecognized(
        CurriculumImportPreview preview,
        int rowNumber,
        string index,
        string name,
        List<CurriculumImportSemesterHours> loads,
        string message)
    {
        preview.Rows.Add(new CurriculumImportRow
        {
            RowNumber = rowNumber,
            Index = index,
            Name = name,
            SemesterHours = loads,
            IsRecognized = false,
            Message = message
        });
    }

    private sealed record SemesterColumn(int Column, int Semester);
}
