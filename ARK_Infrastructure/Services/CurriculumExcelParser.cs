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

    /// <summary>Общая нагрузка (колонка F).</summary>
    public int TotalLoad { get; set; }

    /// <summary>Самостоятельная учебная работа (колонка G).</summary>
    public int IndependentWork { get; set; }

    /// <summary>Нагрузка во взаимодействии с преподавателем (колонка H).</summary>
    public int TotalClasses { get; set; }

    /// <summary>Теоретическое обучение (колонка I).</summary>
    public int Theory { get; set; }

    /// <summary>Лабораторные и практические занятия (колонка J).</summary>
    public int Labs { get; set; }

    /// <summary>Курсовые работы и проекты (колонка K).</summary>
    public int Coursework { get; set; }

    /// <summary>Учебная и производственная практики (колонка L).</summary>
    public int Practice { get; set; }

    /// <summary>Консультации (колонка M).</summary>
    public int Consultations { get; set; }

    /// <summary>Промежуточная аттестация (колонка N).</summary>
    public int Attestation { get; set; }

    /// <summary>Сумма часов по семестрам.</summary>
    public int SemesterTotal => SemesterHours.Sum(load => load.Hours);

    /// <summary>Сумма семестров, самостоятельной работы, консультаций и аттестации.</summary>
    public int ComputedTotal => SemesterTotal + IndependentWork + Consultations + Attestation;

    /// <summary>Итог строки: общая нагрузка из Excel либо расчётная сумма.</summary>
    public int TotalHours => TotalLoad > 0 ? TotalLoad : ComputedTotal;

    /// <summary>Сходится ли итог Excel с суммой семестров и видов нагрузки.</summary>
    public bool IsConverged => TotalLoad <= 0 || ComputedTotal == TotalLoad;
}

public sealed class CurriculumImportSemesterHours
{
    public int SemesterNumber { get; set; }
    public int Hours { get; set; }
    public bool IsExam { get; set; }
    public bool IsTest { get; set; }
    public bool IsDiffTest { get; set; }
}

/// <summary>Результат разбора Excel до сохранения в базу.</summary>
public sealed class CurriculumImportPreview
{
    public string FileName { get; set; } = string.Empty;
    public string SheetName { get; set; } = string.Empty;
    public int? CurriculumId { get; set; }
    public List<CurriculumImportRow> Rows { get; set; } = new();
    public List<string> Warnings { get; set; } = new();

    /// <summary>Итог из строки «Всего» листа Excel (либо сумма по строкам).</summary>
    public int TotalHours { get; set; }

    /// <summary>Сумма часов по семестрам всех распознанных строк.</summary>
    public int SemesterTotal { get; set; }

    /// <summary>Сумма общей нагрузки (колонка F) всех распознанных строк.</summary>
    public int RowTotalLoad { get; set; }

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
/// наименования, часы по семестрам и итоговые колонки нагрузки (F–N).
/// Пустые строки, нумерация колонок и итоговые строки (циклы, модули, «Всего»)
/// пропускаются.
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

    private static readonly Regex FormSemesterPattern = new(
        @"\d{1,2}",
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

        if (!TryFindHeader(worksheet, lastRow, lastColumn, out var header))
        {
            reason = "не найдены заголовки «Индекс», «Наименование» и семестры";
            return false;
        }

        if (header.SemesterColumns.Count == 0)
        {
            reason = "не найдены колонки с часами по семестрам";
            return false;
        }

        var ignored = 0;
        var rawRows = new List<RawRow>();
        var reachedTotalRow = false;

        for (var rowNumber = header.Row + 1; rowNumber <= lastRow; rowNumber++)
        {
            var rawIndex = NormalizeIndex(ReadText(worksheet.Cell(rowNumber, header.IndexColumn)));
            var name = NormalizeName(ReadText(worksheet.Cell(rowNumber, header.NameColumn)));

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

            var loads = ReadSemesterHours(
                worksheet,
                rowNumber,
                header.SemesterColumns,
                ReadFormSemesters(worksheet, rowNumber, header.ExamColumn),
                ReadFormSemesters(worksheet, rowNumber, header.TestColumn),
                ReadFormSemesters(worksheet, rowNumber, header.DiffTestColumn));

            rawRows.Add(new RawRow(
                rowNumber,
                rawIndex,
                name,
                loads,
                ReadHours(worksheet, rowNumber, header.TotalLoadColumn),
                ReadHours(worksheet, rowNumber, header.IndependentColumn),
                ReadHours(worksheet, rowNumber, header.TotalClassesColumn),
                ReadHours(worksheet, rowNumber, header.TheoryColumn),
                ReadHours(worksheet, rowNumber, header.LabsColumn),
                ReadHours(worksheet, rowNumber, header.CourseworkColumn),
                ReadHours(worksheet, rowNumber, header.PracticeColumn),
                ReadHours(worksheet, rowNumber, header.ConsultationsColumn),
                ReadHours(worksheet, rowNumber, header.AttestationColumn)));
        }

        var modulesWithChildren = FindModulesWithChildren(rawRows);
        var seenIndexes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new CurriculumImportPreview
        {
            FileName = fileName,
            SheetName = worksheet.Name,
            CurriculumId = curriculumId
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
                AddUnrecognized(result, raw, "Неверный формат индекса");
                continue;
            }

            if (string.IsNullOrWhiteSpace(raw.Name))
            {
                AddUnrecognized(result, raw, "Не указано наименование дисциплины");
                continue;
            }

            if (raw.Loads.Count == 0)
            {
                AddUnrecognized(result, raw, "Не найдены часы по семестрам");
                continue;
            }

            if (!string.IsNullOrWhiteSpace(raw.Index) && !seenIndexes.Add(raw.Index))
            {
                AddUnrecognized(result, raw, $"Индекс «{raw.Index}» уже встречался выше");
                continue;
            }

            result.Rows.Add(CreateRow(raw, isRecognized: true, message: null));
        }

        var recognizedRows = result.Rows.Where(row => row.IsRecognized).ToList();
        result.RowTotalLoad = recognizedRows.Sum(row => row.TotalLoad);
        result.SemesterTotal = recognizedRows.Sum(row => row.SemesterTotal);

        var grandTotal = FindGrandTotal(worksheet, header.Row, lastRow, lastColumn);
        result.TotalHours = grandTotal is > 0 ? grandTotal.Value : result.RowTotalLoad;

        foreach (var row in recognizedRows.Where(row => !row.IsConverged))
        {
            result.Warnings.Add(
                $"Строка {row.RowNumber} ({row.Index}): сумма по семестрам и видам нагрузки " +
                $"{row.ComputedTotal} ч. не совпадает с общей нагрузкой {row.TotalLoad} ч.");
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
        out HeaderMap header)
    {
        header = null!;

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

            var indexColumn = index > 0 ? index : (name > 1 ? 1 : 0);
            if (indexColumn == 0)
                continue;

            var headerRows = GetHeaderRows(worksheet, rowNumber, lastRow, indexColumn);
            var semesters = FindSemesterColumns(worksheet, headerRows, lastColumn, name);
            if (semesters.Count == 0)
                continue;

            var columns = FindLoadColumns(worksheet, headerRows, lastColumn, name, indexColumn);
            header = new HeaderMap(
                rowNumber,
                indexColumn,
                name,
                columns.Exam,
                columns.Test,
                columns.DiffTest,
                columns.TotalLoad,
                columns.Independent,
                columns.TotalClasses,
                columns.Theory,
                columns.Labs,
                columns.Coursework,
                columns.Practice,
                columns.Consultations,
                columns.Attestation,
                semesters);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Строки заголовка (до первой строки с индексом дисциплины): в реальных
    /// планах заголовок занимает 3–5 строк, включая объединённые ячейки.
    /// </summary>
    private static List<int> GetHeaderRows(
        IXLWorksheet worksheet,
        int headerRow,
        int lastRow,
        int indexColumn)
    {
        var result = new List<int>();
        for (var offset = 0; offset <= 5 && headerRow + offset <= lastRow; offset++)
        {
            var rowNumber = headerRow + offset;
            if (offset > 0)
            {
                var indexText = ReadText(worksheet.Cell(rowNumber, indexColumn));
                if (!string.IsNullOrWhiteSpace(indexText) &&
                    !indexText.Contains("индекс", StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }
            }

            result.Add(rowNumber);
        }

        return result;
    }

    private static List<SemesterColumn> FindSemesterColumns(
        IXLWorksheet worksheet,
        IReadOnlyList<int> headerRows,
        int lastColumn,
        int nameColumn)
    {
        var result = new List<SemesterColumn>();

        for (var column = nameColumn + 1; column <= lastColumn; column++)
        {
            var semester = 0;

            // Заголовок может занимать одну или несколько строк: «I курс»,
            // «1 семестр / 17 недель», объединённые ячейки и сдвиги.
            foreach (var rowNumber in headerRows)
            {
                var text = ReadText(worksheet.Cell(rowNumber, column));
                if (string.IsNullOrWhiteSpace(text))
                    continue;

                var match = SemesterHeaderPattern.Match(text);
                if (match.Success &&
                    int.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, out var number) &&
                    number is >= 1 and <= 12)
                {
                    semester = number;
                    break;
                }
            }

            if (semester > 0)
                result.Add(new SemesterColumn(column, semester));
        }

        return result.OrderBy(item => item.Semester).ThenBy(item => item.Column).ToList();
    }

    private static LoadColumns FindLoadColumns(
        IXLWorksheet worksheet,
        IReadOnlyList<int> headerRows,
        int lastColumn,
        int nameColumn,
        int indexColumn)
    {
        var texts = new string[lastColumn + 1];
        for (var column = 1; column <= lastColumn; column++)
        {
            if (column == nameColumn || column == indexColumn)
                continue;

            texts[column] = string.Join(" ",
                headerRows.Select(rowNumber => ReadText(worksheet.Cell(rowNumber, column))))
                .ToLowerInvariant();
        }

        int? exam = null;
        int? test = null;
        int? diffTest = null;

        for (var column = 1; column <= lastColumn; column++)
        {
            var text = texts[column];
            if (string.IsNullOrWhiteSpace(text))
                continue;

            if (exam is null && text.Contains("экзамен"))
                exam = column;
            if (diffTest is null && text.Contains("дифференц"))
                diffTest = column;
            if (test is null && text.Contains("зачет") && !text.Contains("дифференц"))
                test = column;
        }

        int? totalLoad = null;
        int? independent = null;
        int? totalClasses = null;
        int? theory = null;
        int? labs = null;
        int? coursework = null;
        int? practice = null;
        int? consultations = null;
        int? attestation = null;

        for (var column = 1; column <= lastColumn; column++)
        {
            var text = texts[column];
            if (string.IsNullOrWhiteSpace(text))
                continue;

            if (totalLoad is null && MatchesTotalLoad(text))
                totalLoad = column;
            if (independent is null && text.Contains("самостоятельн"))
                independent = column;
            if (totalClasses is null &&
                (text.Contains("во взаимодействии") ||
                 text.Contains("всего учебных занятий") ||
                 text.Contains("обязательная")))
            {
                totalClasses = column;
            }
            if (theory is null && text.Contains("теоретическ"))
                theory = column;
            if (labs is null &&
                (text.Contains("лаб.") || text.Contains("лаборатор") || text.Contains("практ. занят")))
            {
                labs = column;
            }
            if (coursework is null && text.Contains("курсов"))
                coursework = column;
            if (practice is null && text.Contains("практик"))
                practice = column;
            if (consultations is null && text.Contains("консультац"))
                consultations = column;

            // «Промежуточная аттестация» в заголовке колонки N. Колонку с
            // формами аттестации (C/D/E) не берём — там экзамены и зачёты.
            if (attestation is null &&
                text.Contains("промежуточная аттестация") &&
                column != exam && column != test && column != diffTest)
            {
                attestation = column;
            }
        }

        if (attestation is null)
        {
            for (var column = lastColumn; column >= 1; column--)
            {
                var text = texts[column];
                if (string.IsNullOrWhiteSpace(text) || !text.Contains("аттестац"))
                    continue;
                if (column == exam || column == test || column == diffTest)
                    continue;

                attestation = column;
                break;
            }
        }

        return new LoadColumns(
            exam,
            test,
            diffTest,
            totalLoad,
            independent,
            totalClasses,
            theory,
            labs,
            coursework,
            practice,
            consultations,
            attestation);
    }

    private static bool MatchesTotalLoad(string text) =>
        text.Contains("объем образовательной") ||
        text.Contains("объём образовательной") ||
        text.Contains("всего часов") ||
        text.Contains("итого часов") ||
        text.Contains("общий объем") ||
        text.Contains("общий объём") ||
        text.Contains("максимальная");

    private static List<CurriculumImportSemesterHours> ReadSemesterHours(
        IXLWorksheet worksheet,
        int rowNumber,
        IEnumerable<SemesterColumn> semesterColumns,
        IReadOnlySet<int> exams,
        IReadOnlySet<int> tests,
        IReadOnlySet<int> diffTests)
    {
        // В одном семестре может быть несколько колонок (например, «4 семестр»
        // на 18 недель и «4 семестр» на 1 неделю) — часы суммируются.
        var bySemester = new Dictionary<int, CurriculumImportSemesterHours>();

        foreach (var column in semesterColumns)
        {
            var hours = ReadHours(worksheet.Cell(rowNumber, column.Column));
            if (hours <= 0)
                continue;

            if (!bySemester.TryGetValue(column.Semester, out var load))
            {
                load = new CurriculumImportSemesterHours { SemesterNumber = column.Semester };
                bySemester[column.Semester] = load;
            }

            load.Hours += hours;
        }

        // Формы аттестации могут относиться к семестру без часов в колонке
        // семестра — всё равно сохраняем флаг.
        foreach (var semester in exams.Concat(tests).Concat(diffTests).Distinct())
        {
            if (!bySemester.TryGetValue(semester, out var load))
            {
                load = new CurriculumImportSemesterHours { SemesterNumber = semester };
                bySemester[semester] = load;
            }

            load.IsExam |= exams.Contains(semester);
            load.IsTest |= tests.Contains(semester);
            load.IsDiffTest |= diffTests.Contains(semester);
        }

        return bySemester.Values
            .OrderBy(load => load.SemesterNumber)
            .ToList();
    }

    private static HashSet<int> ReadFormSemesters(
        IXLWorksheet worksheet,
        int rowNumber,
        int? column)
    {
        var result = new HashSet<int>();
        if (column is null)
            return result;

        var text = ReadText(worksheet.Cell(rowNumber, column.Value));
        if (string.IsNullOrWhiteSpace(text))
            return result;

        foreach (Match match in FormSemesterPattern.Matches(text))
        {
            if (int.TryParse(match.Value, CultureInfo.InvariantCulture, out var semester) &&
                semester is >= 1 and <= 12)
            {
                result.Add(semester);
            }
        }

        return result;
    }

    private static int ReadHours(
        IXLWorksheet worksheet,
        int rowNumber,
        int? column)
    {
        return column is null ? 0 : ReadHours(worksheet.Cell(rowNumber, column.Value));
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

    private static int? FindGrandTotal(
        IXLWorksheet worksheet,
        int headerRow,
        int lastRow,
        int lastColumn)
    {
        int? result = null;

        for (var rowNumber = headerRow + 1; rowNumber <= lastRow; rowNumber++)
        {
            var first = NormalizeName(ReadText(worksheet.Cell(rowNumber, 1)));
            var second = NormalizeName(ReadText(worksheet.Cell(rowNumber, 2)));
            if (!IsExactTotalLabel(first) && !IsExactTotalLabel(second))
                continue;

            var max = 0;
            for (var column = 1; column <= lastColumn; column++)
                max = Math.Max(max, ReadHours(worksheet.Cell(rowNumber, column)));

            if (max > 0)
                result = max;
        }

        return result;
    }

    private static bool IsExactTotalLabel(string value) =>
        value.Equals("Всего", StringComparison.OrdinalIgnoreCase) ||
        value.Equals("Итого", StringComparison.OrdinalIgnoreCase);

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

    private static CurriculumImportRow CreateRow(RawRow raw, bool isRecognized, string? message) => new()
    {
        RowNumber = raw.RowNumber,
        Index = raw.Index,
        Name = raw.Name,
        SemesterHours = raw.Loads,
        IsRecognized = isRecognized,
        Message = message,
        TotalLoad = raw.TotalLoad,
        IndependentWork = raw.IndependentWork,
        TotalClasses = raw.TotalClasses,
        Theory = raw.Theory,
        Labs = raw.Labs,
        Coursework = raw.Coursework,
        Practice = raw.Practice,
        Consultations = raw.Consultations,
        Attestation = raw.Attestation
    };

    private static void AddUnrecognized(
        CurriculumImportPreview preview,
        RawRow raw,
        string message)
    {
        preview.Rows.Add(CreateRow(raw, isRecognized: false, message));
    }

    private sealed record SemesterColumn(int Column, int Semester);

    private sealed record LoadColumns(
        int? Exam,
        int? Test,
        int? DiffTest,
        int? TotalLoad,
        int? Independent,
        int? TotalClasses,
        int? Theory,
        int? Labs,
        int? Coursework,
        int? Practice,
        int? Consultations,
        int? Attestation);

    private sealed record HeaderMap(
        int Row,
        int IndexColumn,
        int NameColumn,
        int? ExamColumn,
        int? TestColumn,
        int? DiffTestColumn,
        int? TotalLoadColumn,
        int? IndependentColumn,
        int? TotalClassesColumn,
        int? TheoryColumn,
        int? LabsColumn,
        int? CourseworkColumn,
        int? PracticeColumn,
        int? ConsultationsColumn,
        int? AttestationColumn,
        List<SemesterColumn> SemesterColumns);

    private sealed record RawRow(
        int RowNumber,
        string Index,
        string Name,
        List<CurriculumImportSemesterHours> Loads,
        int TotalLoad,
        int IndependentWork,
        int TotalClasses,
        int Theory,
        int Labs,
        int Coursework,
        int Practice,
        int Consultations,
        int Attestation);
}
