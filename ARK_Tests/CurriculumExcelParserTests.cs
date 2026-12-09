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
        Assert.Contains("не распознан", unrecognized.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(preview.Warnings, warning => warning.Contains("Не распознано"));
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
