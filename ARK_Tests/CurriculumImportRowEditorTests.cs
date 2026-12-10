using ark_app.Models;
using ark_app.ViewModels;

namespace ARK_Tests;

public class CurriculumImportRowEditorTests
{
    [Fact]
    public void RecognizedRow_IsIncludedAndValidByDefault()
    {
        var row = NewRow(isRecognized: true);

        Assert.True(row.Include);
        Assert.True(row.IsValid);
        Assert.Equal("Готово", row.Detail);
    }

    [Fact]
    public void UnrecognizedRow_IsExcludedByDefaultAndShowsParserMessage()
    {
        var row = NewRow(isRecognized: false, message: "Неверный формат индекса");

        Assert.False(row.Include);
        Assert.True(row.IsValid);
        Assert.Equal("Неверный формат индекса", row.Detail);
        Assert.Equal("Неверный формат индекса", row.SourceMessage);
    }

    [Fact]
    public void CorrectedUnrecognizedRow_CanBeIncludedAndImported()
    {
        var row = NewRow(isRecognized: false, message: "Индекс «1» не распознан");

        row.Index = "09.02.01";
        row.Name = "Основы алгоритмизации";
        row.Semester1 = "36";
        row.Semester2 = string.Empty;
        row.Semester3 = "18";
        row.Include = true;

        Assert.True(row.IsValid);
        Assert.Equal(54, row.TotalHours);
        Assert.Equal("Исправлена вручную", row.Detail);

        var loads = row.ToSemesterLoads();
        Assert.Equal(2, loads.Count);
        Assert.Contains(loads, load => load.SemesterNumber == 1 && load.Hours == 36);
        Assert.Contains(loads, load => load.SemesterNumber == 3 && load.Hours == 18);
    }

    [Fact]
    public void IncludedRowWithoutHours_IsInvalid()
    {
        var row = NewRow(isRecognized: false);
        row.Include = true;
        row.Name = "Математика";
        row.Semester1 = string.Empty;
        row.Semester2 = string.Empty;

        Assert.False(row.IsValid);
        Assert.Equal("Укажите часы", row.Detail);
    }

    [Fact]
    public void IncludedRowWithoutName_IsInvalid()
    {
        var row = NewRow(isRecognized: false);
        row.Include = true;
        row.Name = string.Empty;
        row.Semester1 = "10";

        Assert.False(row.IsValid);
        Assert.Equal("Укажите наименование", row.Detail);
    }

    [Fact]
    public void SemesterInput_KeepsDigitsOnlyAndRecomputesTotal()
    {
        var row = NewRow(isRecognized: true);

        row.Semester1 = "1a2 ч";
        row.Semester2 = "abc";

        Assert.Equal("12", row.Semester1);
        Assert.Equal(string.Empty, row.Semester2);
        Assert.Equal(12, row.TotalHours);
    }

    private static CurriculumImportRowEditor NewRow(
        bool isRecognized,
        string? message = null) =>
        new(new CurriculumImportRowDto
        {
            RowNumber = 9,
            Index = isRecognized ? "ОГСЭ.01" : "ОУД",
            Name = isRecognized ? "История" : "Общие дисциплины",
            IsRecognized = isRecognized,
            Message = message,
            SemesterHours = new List<SemesterLoadDto>
            {
                new() { SemesterNumber = 1, Hours = 40 },
                new() { SemesterNumber = 2, Hours = 20 }
            }
        });
}
