using ark_app.Models;
using ark_app.Services;
using ark_app.ViewModels;
using NSubstitute;

namespace ARK_Tests;

public class StudentViewModelTests
{
    [Fact]
    public void GroupColumnCountSafe_NeverReturnsZero()
    {
        var vm = NewViewModel();

        vm.GroupColumnCount = 0;
        Assert.Equal(1, vm.GroupColumnCountSafe);

        vm.GroupColumnCount = 4;
        Assert.Equal(4, vm.GroupColumnCountSafe);
    }

    [Fact]
    public void FilterDateText_UsesRussianMonthName()
    {
        var vm = NewViewModel();
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 2));

        Assert.Contains("декабря", vm.FilterDateText);
        Assert.Contains("2026", vm.FilterDateText);
    }

    [Fact]
    public void DateCommands_MoveSelectedDate()
    {
        var vm = NewViewModel();
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 2));

        vm.PreviousDayCommand.Execute(null);
        Assert.Equal(new DateTime(2026, 12, 1), vm.SelectedDate!.Value.Date);

        vm.NextDayCommand.Execute(null);
        Assert.Equal(new DateTime(2026, 12, 2), vm.SelectedDate!.Value.Date);
    }

    [Fact]
    public void CellViewModel_ExposesEntryContent_AndEmptyState()
    {
        var filled = new ScheduleCellViewModel
        {
            Entry = new ScheduleEntryDto
            {
                Discipline = "Математика",
                Teacher = "Е. А. Иванова",
                Cabinet = "101"
            }
        };

        Assert.True(filled.HasEntry);
        Assert.Equal("Математика", filled.Discipline);
        Assert.Equal("Е. А. Иванова", filled.Teacher);
        Assert.Equal("Ауд. 101", filled.CabinetLabel);

        var empty = new ScheduleCellViewModel();
        Assert.False(empty.HasEntry);
        Assert.Equal(string.Empty, empty.Discipline);
        Assert.Equal(string.Empty, empty.CabinetLabel);
    }

    [Fact]
    public void CellViewModel_WithParallelSubgroups_ShowsBothEntryLines()
    {
        var cell = new ScheduleCellViewModel
        {
            Entries = new List<ScheduleEntryDto>
            {
                new()
                {
                    Id = 1, Discipline = "Математика", SubgroupId = 10, SubgroupNumber = "1",
                    Teacher = "Иванова Е. А.", Cabinet = "101", GroupNumber = "101"
                },
                new()
                {
                    Id = 2, Discipline = "Информатика", SubgroupId = 11, SubgroupNumber = "2",
                    Teacher = "Петров А. В.", Cabinet = "202", GroupNumber = "101"
                }
            }
        };

        Assert.True(cell.HasEntry);
        Assert.True(cell.HasMultipleEntries);
        Assert.Equal(2, cell.EntryLines.Count);
        Assert.Contains(cell.EntryLines, line =>
            line.Discipline.Contains("Математика") && line.Discipline.Contains("Подгруппа 1"));
        Assert.Contains(cell.EntryLines, line =>
            line.Discipline.Contains("Информатика") && line.Discipline.Contains("Подгруппа 2"));
    }

    [Fact]
    public void CellViewModel_WithReplacement_HighlightsOrangeAndShowsReplacementTeacher()
    {
        var cell = new ScheduleCellViewModel
        {
            Entry = new ScheduleEntryDto
            {
                Discipline = "Математика",
                Teacher = "Иванов И. И.",
                ReplacementTeacherId = 2,
                ReplacementTeacher = "Петров П. П.",
                IsReplacement = true,
                Cabinet = "101"
            }
        };

        Assert.True(cell.IsReplacement);
        Assert.Equal("#FFF3E6", cell.Background);
        Assert.Equal("#D98032", cell.BorderBrush);
        Assert.Equal("Петров П. П. (замена)", cell.Teacher);
        var line = Assert.Single(cell.EntryLines);
        Assert.True(line.IsReplacement);
        Assert.Equal("#D98032", line.TeacherBrush);
        Assert.Equal("Петров П. П. (замена)", line.Teacher);
    }

    [Fact]
    public void CellViewModel_WithExamAssistants_ExposesAssistantLine()
    {
        var cell = new ScheduleCellViewModel
        {
            Entry = new ScheduleEntryDto
            {
                Discipline = "Математика",
                Teacher = "Иванов И. И.",
                Assistants = new List<string> { "Петров П. П.", "Сидоров С. С." }
            }
        };

        var line = Assert.Single(cell.EntryLines);
        Assert.True(line.HasAssistants);
        Assert.Equal("Ассистенты: Петров П. П., Сидоров С. С.", line.AssistantLine);
    }

    [Fact]
    public void WeekCellViewModel_ShowsGroupNumber()
    {
        var cell = new WeekCellViewModel
        {
            Entry = new ScheduleEntryDto { Discipline = "Физика", GroupNumber = "101", Cabinet = "204" }
        };

        Assert.True(cell.HasEntry);
        Assert.Equal("101", cell.GroupNumber);
        Assert.Equal("Ауд. 204", cell.CabinetLabel);
    }

    [Fact]
    public void WeekRows_ProvideSafeColumnCount()
    {
        var row = new WeekRowViewModel
        {
            Cells = new List<WeekCellViewModel>()
        };

        Assert.Equal(1, row.SafeColumnCount);

        row = new WeekRowViewModel
        {
            Cells = new List<WeekCellViewModel> { new(), new(), new(), new(), new(), new() }
        };

        Assert.Equal(6, row.SafeColumnCount);
    }

    private static StudentViewModel NewViewModel()
    {
        var api = Substitute.For<IApiClient>();
        api.GetCorpusesAsync().Returns(new List<CorpusDto>());
        return new StudentViewModel(api);
    }
}
