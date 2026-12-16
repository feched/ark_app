using ARK_Infrastructure.Services;

namespace ARK_Tests;

public class CurriculumExcelParserTests
{
    private readonly CurriculumExcelParser _parser = new();

    [Fact]
    public void Parse_StandardPlan_ExtractsDisciplinesAndSemesterHours()
    {
        using var stream = new MemoryStream(CurriculumImportTestData.CreateStandardWorkbook());

        var preview = _parser.Parse(stream, "plan.xlsx", curriculumId: 42);

        Assert.Equal("plan.xlsx", preview.FileName);
        Assert.Equal("Учебный план", preview.SheetName);
        Assert.Equal(42, preview.CurriculumId);
        Assert.Equal(3, preview.RecognizedCount);
        Assert.Equal(1, preview.SkippedCount);

        var russian = preview.Rows.Single(row => row.Index == "ОУД.01");
        Assert.True(russian.IsRecognized);
        Assert.Equal("Русский язык", russian.Name);
        Assert.Equal(100, russian.TotalHours);
        Assert.Equal(50, russian.SemesterHours.Single(load => load.SemesterNumber == 1).Hours);
        Assert.Equal(50, russian.SemesterHours.Single(load => load.SemesterNumber == 2).Hours);

        var database = preview.Rows.Single(row => row.Index == "ОП.03");
        Assert.Equal("Базы данных", database.Name);
        Assert.Equal(120, database.TotalHours);
        Assert.Equal(2, database.SemesterHours.Count);

        var unrecognized = preview.Rows.Single(row => !row.IsRecognized);
        Assert.Equal("???", unrecognized.Index);
        Assert.Contains("формат индекса", unrecognized.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(preview.Warnings, warning => warning.Contains("Не распознано"));
    }

    [Fact]
    public void Parse_ServiceRows_AreNotShownInPreview()
    {
        using var stream = new MemoryStream(CurriculumImportTestData.CreateWorkbookWithServiceRows());

        var preview = _parser.Parse(stream, "service.xlsx");

        // Нумерация колонок, циклы, разделы, ПМ-контейнер и итог не попадают в строки.
        Assert.DoesNotContain(preview.Rows, row => row.Name == "Общие дисциплины");
        Assert.DoesNotContain(preview.Rows, row => row.Name == "Социально-гуманитарный цикл");
        Assert.DoesNotContain(preview.Rows, row => row.Name == "Профессиональные модули");
        Assert.DoesNotContain(preview.Rows, row => row.Index == "ПМ.01");
        Assert.DoesNotContain(preview.Rows, row => row.Name == "Всего");
        Assert.DoesNotContain(preview.Rows, row => row.Index is "1" or "7,10" or "О.00");

        Assert.Equal(5, preview.RecognizedCount);
        Assert.Equal(1, preview.SkippedCount);
        Assert.True(preview.IgnoredCount > 0);

        var broken = preview.Rows.Single(row => !row.IsRecognized);
        Assert.Equal("???", broken.Index);
        Assert.Equal("Неверный формат индекса", broken.Message);

        // Точка в конце индекса из реальных планов не мешает распознаванию.
        var practice = preview.Rows.Single(row => row.Name == "Производственная практика");
        Assert.Equal("ПП.02", practice.Index);
    }

    [Fact]
    public void Parse_ClassHoursAndImportantTalks_AreSeparateDisciplines()
    {
        using var stream = new MemoryStream(CurriculumImportTestData.CreateWorkbookWithServiceRows());

        var preview = _parser.Parse(stream, "activities.xlsx");

        var classHours = preview.Rows.Single(row => row.Name == "Классные часы");
        var talks = preview.Rows.Single(row => row.Name == "Разговоры о важном");

        Assert.True(classHours.IsRecognized);
        Assert.True(talks.IsRecognized);
        Assert.NotSame(classHours, talks);
        Assert.Equal(17, classHours.TotalHours);
        Assert.Equal(35, talks.TotalHours);
    }

    [Fact]
    public void Parse_ShiftedMergedHeader_BindsHoursToSemesterColumns()
    {
        using var stream = new MemoryStream(CurriculumImportTestData.CreateWorkbookWithMergedShiftedHeader());

        var preview = _parser.Parse(stream, "shifted.xlsx");

        Assert.Equal(2, preview.RecognizedCount);

        var database = preview.Rows.Single(row => row.Index == "ОП.03");
        Assert.Equal(60, database.SemesterHours.Single(load => load.SemesterNumber == 1).Hours);
        Assert.Equal(60, database.SemesterHours.Single(load => load.SemesterNumber == 2).Hours);

        var mdk = preview.Rows.Single(row => row.Index == "МДК.01.01");
        Assert.Equal(40, mdk.SemesterHours.Single(load => load.SemesterNumber == 1).Hours);
        Assert.Equal(20, mdk.SemesterHours.Single(load => load.SemesterNumber == 2).Hours);
    }

    [Fact]
    public void Parse_RealPlan09_02_11_ExtractsOnlyDisciplinesAndMatchesTotalHours()
    {
        Assert.True(File.Exists(CurriculumImportTestData.RealPlanPath),
            $"Не найден тестовый файл: {CurriculumImportTestData.RealPlanPath}");

        using var stream = File.OpenRead(CurriculumImportTestData.RealPlanPath);

        var preview = _parser.Parse(stream, "09.02.11 ИС_(РУПО)_УП_2026.xlsx", curriculumId: 7);

        Assert.Equal(52, preview.RecognizedCount);
        Assert.Equal(0, preview.SkippedCount);
        Assert.True(preview.IgnoredCount > 0);

        // Контейнеры ПМ.xx не дублируют часы своих МДК и практик.
        Assert.DoesNotContain(preview.Rows, row => row.Index.StartsWith("ПМ.", StringComparison.Ordinal));
        Assert.DoesNotContain(preview.Rows, row => row.Name == "Общие дисциплины");

        // Сумма часов совпадает с итогом по видам нагрузки в файле
        // (дисциплины и МДК + учебная + производственная + преддипломная практики).
        Assert.Equal(5768, preview.Rows.Sum(row => row.TotalHours));
        Assert.Equal(5508, preview.SemesterTotal);
        Assert.Equal(5624, preview.RowTotalLoad);

        // Итог листа по строке exact «Всего» с учётом ПА и ГИА.
        Assert.Equal(5940, preview.TotalHours);

        var russian = preview.Rows.Single(row => row.Index == "ОУД.01");
        Assert.Equal("Русский язык", russian.Name);
        Assert.Equal(78, russian.TotalLoad);
        Assert.Equal(0, russian.IndependentWork);
        Assert.Equal(72, russian.TotalClasses);
        Assert.Equal(6, russian.Attestation);
        Assert.Equal(72, russian.SemesterTotal);
        Assert.Equal(34, russian.SemesterHours.Single(load => load.SemesterNumber == 1).Hours);
        Assert.Equal(38, russian.SemesterHours.Single(load => load.SemesterNumber == 2).Hours);
        Assert.True(russian.SemesterHours.Single(load => load.SemesterNumber == 2).IsExam);
        Assert.False(russian.SemesterHours.Single(load => load.SemesterNumber == 1).IsExam);

        // Зачёт (D) и дифференцированный зачёт (E) проставляются по семестрам.
        var literature = preview.Rows.Single(row => row.Index == "ОУД.02");
        Assert.True(literature.SemesterHours.Single(load => load.SemesterNumber == 2).IsDiffTest);

        var prediploma = preview.Rows.Single(row => row.Index == "ПДП.00");
        Assert.Equal(0, prediploma.TotalLoad);
        Assert.Equal(144, prediploma.TotalHours);
        Assert.Equal(144, prediploma.SemesterTotal);
    }

    [Fact]
    public void Parse_DuplicateIndex_MarksSecondRowAsUnrecognized()
    {
        using var stream = new MemoryStream(CurriculumImportTestData.CreateWorkbookWithDuplicateIndex());

        var preview = _parser.Parse(stream, "duplicate.xlsx");

        Assert.Equal(2, preview.RecognizedCount);
        Assert.Equal(1, preview.SkippedCount);

        var duplicate = preview.Rows.Single(row => !row.IsRecognized);
        Assert.Equal("Литература", duplicate.Name);
        Assert.Contains("уже встречался", duplicate.Message, StringComparison.OrdinalIgnoreCase);

        var history = preview.Rows.Single(row => row.Index == "СГ.02");
        Assert.Equal(80, history.TotalHours);
        Assert.Single(history.SemesterHours);
    }

    [Fact]
    public void Parse_WorkbookWithoutHeader_ThrowsWithClearMessage()
    {
        using var stream = new MemoryStream(CurriculumImportTestData.CreateWorkbookWithoutHeader());

        var error = Assert.Throws<CurriculumExcelParseException>(
            () => _parser.Parse(stream, "empty.xlsx"));

        Assert.Contains("не найден", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Parse_NotExcelFile_ThrowsWithClearMessage()
    {
        using var stream = new MemoryStream(new byte[] { 1, 2, 3, 4 });

        var error = Assert.Throws<CurriculumExcelParseException>(
            () => _parser.Parse(stream, "broken.xlsx"));

        Assert.Contains("Excel", error.Message, StringComparison.OrdinalIgnoreCase);
    }
}
