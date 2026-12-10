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

    /// <summary>Служебные строки (итоги, заголовки циклов, нумерация), не попавшие в предпросмотр.</summary>
    public int IgnoredCount { get; set; }
}

public sealed class CurriculumExcelParseException : Exception
{
    public CurriculumExcelParseException(string message) : base(message)
    {
    }
}

/// <summary>
/// Разбирает учебный план из .xlsx: находит строку заголовка, индексы дисциплин,
/// наименования и часы по семестрам. Пустые строки, нумерация колонок и итоговые
/// строки (циклы, модули, «Всего») пропускаются.
/// </summary>
public sealed class CurriculumExcelParser
{
    // Допустимые индексы СПО: ОУД.01, СГ.02, ОП.03, МДК.01.01, УП.01, ПП.02, ПДП.00.
    private static readonly Regex IndexPattern = new(
        @"^(?:ОГСЭ|ОУД|МДК|ПДП|СГ|ЕН|ОП|ПМ|УП|ПП|О)(?:\.\d+)+$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ModuleIndexPattern = new(
        @"^ПМ\.(?<module>\d+)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ModuleChildIndexPattern = new(
        @"^(?:МДК|УП|ПП)\.(?<module>\d+)(?:\.\d+)*$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex SemesterHeaderPattern = new(
        @"(?<!\d)(\d{1,2})\s*сем",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex NumberPattern = new(
        @"-?\d+(?:[.,]\d+)?",
        RegexOptions.Compiled);

    // Номера колонок (1, 2, ...), номера пунктов (7,10; 1.1) — не дисциплины.
    private static readonly Regex NumericIndexPattern = new(
        @"^\d+(?:[.,]\d+)*$",
        RegexOptions.Compiled);

    private static readonly Regex WhitespacePattern = new(
        @"\s+",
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

        if (semesterColumns.Count == 0)
        {
            reason = "не найдены колонки с часами по семестрам";
            return false;
        }

        var ignored = 0;
        var rawRows = new List<RawRow>();
        var reachedTotalRow = false;

        for (var rowNumber = headerRow + 1; rowNumber <= lastRow; rowNumber++)
        {
            var rawIndex = NormalizeIndex(ReadText(worksheet.Cell(rowNumber, indexColumn)));
            var name = NormalizeName(ReadText(worksheet.Cell(rowNumber, nameColumn)));
            var loads = ReadSemesterHours(worksheet, rowNumber, semesterColumns);

            if (string.IsNullOrWhiteSpace(rawIndex) && string.IsNullOrWhiteSpace(name))
                continue;

            // Всё, что идёт после итоговой строки, — примечания, КДЗ, ГИА и прочие
            // служебные блоки. Из них берём только строки с корректным индексом.
            if (IsTotalRow(name) || IsTotalRow(rawIndex))
            {
                reachedTotalRow = true;
                ignored++;
                continue;
            }

            if (IsHeaderLike(name) || IsServiceName(name))
            {
                ignored++;
                continue;
            }

            var specialActivity = IsStandaloneActivity(name);

            if (IsNumericIndex(rawIndex))
            {
                // Нумерация колонок и пунктов не является дисциплиной.
                if (!specialActivity)
                {
                    ignored++;
                    continue;
                }

                rawIndex = string.Empty;
            }

            if (string.IsNullOrWhiteSpace(rawIndex) && !specialActivity)
            {
                ignored++;
                continue;
            }

            var validIndex = IsValidIndex(rawIndex);
            if (!validIndex && !specialActivity)
            {
                // В хвостовых служебных блоках (КДЗ, вариативная часть) битые
                // индексы не показываем, чтобы не засорять предпросмотр.
                if (reachedTotalRow)
                {
                    ignored++;
                    continue;
                }
            }

            rawRows.Add(new RawRow(rowNumber, rawIndex, name, loads));
        }

        var modulesWithChildren = FindModulesWithChildren(rawRows);
        var seenIndexes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new CurriculumImportPreview
        {
            FileName = fileName,
            SheetName = worksheet.Name,
            CurriculumId = curriculumId,
            IgnoredCount = ignored
        };

        foreach (var raw in rawRows)
        {
            var specialActivity = IsStandaloneActivity(raw.Name);
            var validIndex = IsValidIndex(raw.Index);

            // ПМ.xx — контейнер для МДК/практик. Если у модуля есть дочерние
            // строки, его часы уже входят в них и учитывать модуль нельзя.
            if (validIndex && IsModuleContainer(raw.Index, modulesWithChildren))
            {
                ignored++;
                continue;
            }

            if (!validIndex && !specialActivity)
            {
                AddUnrecognized(result, raw.RowNumber, raw.Index, raw.Name, raw.Loads,
                    "Неверный формат индекса");
                continue;
            }

            if (string.IsNullOrWhiteSpace(raw.Name))
            {
                AddUnrecognized(result, raw.RowNumber, raw.Index, raw.Name, raw.Loads,
                    "Не указано наименование дисциплины");
                continue;
            }

            if (raw.Loads.Count == 0)
            {
                AddUnrecognized(result, raw.RowNumber, raw.Index, raw.Name, raw.Loads,
                    "Не найдены часы по семестрам");
                continue;
            }

            if (!string.IsNullOrWhiteSpace(raw.Index) && !seenIndexes.Add(raw.Index))
            {
                AddUnrecognized(result, raw.RowNumber, raw.Index, raw.Name, raw.Loads,
                    $"Индекс «{raw.Index}» уже встречался выше");
                continue;
            }

            result.Rows.Add(new CurriculumImportRow
            {
                RowNumber = raw.RowNumber,
                Index = raw.Index,
                Name = raw.Name,
                SemesterHours = raw.Loads,
                IsRecognized = true
            });
        }

        result.IgnoredCount = ignored;

        if (result.SkippedCount > 0)
            result.Warnings.Add($"Не распознано строк: {result.SkippedCount}. Проверьте выделенные строки.");

        if (result.IgnoredCount > 0)
            result.Warnings.Add($"Служебных строк пропущено: {result.IgnoredCount}.");

        if (result.RecognizedCount == 0)
            result.Warnings.Add("В файле не найдено ни одной строки учебного плана.");

        preview = result;
        return true;
    }

    private static HashSet<string> FindModulesWithChildren(IEnumerable<RawRow> rows)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in rows)
        {
            var match = ModuleChildIndexPattern.Match(row.Index);
            if (match.Success)
                result.Add(match.Groups["module"].Value);
        }

        return result;
    }

    private static bool IsModuleContainer(string index, HashSet<string> modulesWithChildren)
    {
        var match = ModuleIndexPattern.Match(index);
        return match.Success && modulesWithChildren.Contains(match.Groups["module"].Value);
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
        var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? headerRow;

        for (var column = nameColumn + 1; column <= lastColumn; column++)
        {
            var semester = 0;

            // Заголовок может занимать одну или несколько строк: «I курс»,
            // «1 семестр / 17 недель», объединённые ячейки и сдвиги.
            for (var rowOffset = 0; rowOffset <= 5 && semester == 0; rowOffset++)
            {
                if (headerRow + rowOffset > lastRow)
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

            if (semester > 0)
                result.Add(new SemesterColumn(column, semester));
        }

        return result.OrderBy(item => item.Semester).ThenBy(item => item.Column).ToList();
    }

    private static List<CurriculumImportSemesterHours> ReadSemesterHours(
        IXLWorksheet worksheet,
        int rowNumber,
        IEnumerable<SemesterColumn> semesterColumns)
    {
        // В одном семестре может быть несколько колонок (например, «4 семестр»
        // на 18 недель и «4 семестр» на 1 неделю) — часы суммируются.
        return semesterColumns
            .Select(column => new
            {
                column.Semester,
                Hours = ReadHours(worksheet.Cell(rowNumber, column.Column))
            })
            .Where(item => item.Hours > 0)
            .GroupBy(item => item.Semester)
            .Select(group => new CurriculumImportSemesterHours
            {
                SemesterNumber = group.Key,
                Hours = group.Sum(item => item.Hours)
            })
            .OrderBy(load => load.SemesterNumber)
            .ToList();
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

    private static string NormalizeIndex(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var normalized = WhitespacePattern.Replace(value.Trim(), string.Empty);
        return normalized.TrimEnd('.', ',', ';', ':');
    }

    private static string NormalizeName(string value) => WhitespacePattern.Replace(value.Trim(), " ");

    private static bool IsValidIndex(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        return IndexPattern.IsMatch(value.Trim());
    }

    private static bool IsNumericIndex(string value) =>
        !string.IsNullOrWhiteSpace(value) && NumericIndexPattern.IsMatch(value.Trim());

    /// <summary>
    /// «Классные часы» и «Разговоры о важном» — отдельные воспитательные
    /// дисциплины. Они могут идти без индекса СПО, но должны попасть в импорт.
    /// </summary>
    private static bool IsStandaloneActivity(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;

        var normalized = NormalizeName(name).ToLowerInvariant();
        var classHours = normalized.Contains("классн") && normalized.Contains("час");
        var importantTalks = normalized.Contains("разговор") && normalized.Contains("важн");
        return classHours || importantTalks;
    }

    private static bool IsHeaderLike(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var normalized = NormalizeName(value).ToLowerInvariant();
        return normalized.Contains("семестр") ||
               normalized.Contains("недел") ||
               normalized.Contains("наименование") ||
               normalized.Contains("индекс") ||
               normalized.Contains("часов") ||
               normalized.Contains("нагрузка");
    }

    private static bool IsTotalRow(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var normalized = NormalizeName(value).ToLowerInvariant();
        return normalized.StartsWith("итого", StringComparison.Ordinal) ||
               normalized.StartsWith("всего", StringComparison.Ordinal) ||
               normalized.StartsWith("в том числе", StringComparison.Ordinal);
    }

    private static bool IsServiceName(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return true;

        var normalized = NormalizeName(value).ToLowerInvariant();

        if (normalized is "общие дисциплины" or "профессиональный цикл")
            return true;

        // Циклы, модули и разделы таблицы, а не конкретные дисциплины.
        if (normalized.Contains("цикл") ||
            normalized.Contains("модули") ||
            normalized.EndsWith("дисциплины", StringComparison.Ordinal) ||
            normalized.EndsWith("практики", StringComparison.Ordinal))
        {
            return true;
        }

        // Итоговые и пояснительные блоки после основной таблицы.
        return normalized.Contains("аттестац") ||
               normalized.Contains("консультац") ||
               normalized.Contains("самостоятельная работа") ||
               normalized.Contains("государственная итоговая") ||
               normalized.Contains("защита диплом") ||
               normalized.Contains("демонстрационный экзамен");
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
    private sealed record RawRow(
        int RowNumber,
        string Index,
        string Name,
        List<CurriculumImportSemesterHours> Loads);
}
