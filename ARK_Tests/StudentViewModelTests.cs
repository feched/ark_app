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

    [Fact]
    public async Task BackCommand_InvokesOnExit_ForGuestAndForAuthorizedStudent()
    {
        var api = Substitute.For<IApiClient>();
        api.GetCorpusesAsync().Returns(new List<CorpusDto>());

        var exits = 0;
        Func<Task> onExit = () =>
        {
            exits++;
            return Task.CompletedTask;
        };

        // Гость (публичное расписание) — возврат на экран входа.
        var guest = new StudentViewModel(api, onExit);
        Assert.True(guest.IsGuest);
        await guest.BackCommand.ExecuteAsync(null);
        Assert.Equal(1, exits);

        // Авторизованный студент — выход из аккаунта и возврат на вход.
        api.IsAuthenticated.Returns(true);
        var student = new StudentViewModel(api, onExit);
        Assert.False(student.IsGuest);
        await student.BackCommand.ExecuteAsync(null);
        Assert.Equal(2, exits);
    }

    [Fact]
    public async Task DownloadPdfCommand_UsesSelectedCorpusGroupAndDate_AndSavesFile()
    {
        var corpus = new CorpusDto { Id = 7, NameCorpus = "Главный корпус" };
        var api = Substitute.For<IApiClient>();
        api.GetCorpusesAsync().Returns(new List<CorpusDto> { corpus });
        api.GetGroupsAsync(7).Returns(new List<GroupDto>
        {
            new() { Id = 5, NumberGroup = "101" }
        });
        api.GetCorpusScheduleAsync(7, Arg.Any<DateTime>(), Arg.Any<int?>())
            .Returns(new CorpusScheduleDto { CorpusId = 7, CorpusName = corpus.NameCorpus, Date = "2026-12-26" });

        var pdfBytes = new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31 };
        api.DownloadSchedulePdfAsync(7, new DateTime(2026, 12, 26), 5, null)
            .Returns(SchedulePdfResult.Ok(pdfBytes));

        byte[]? savedBytes = null;
        string? savedName = null;
        var vm = new StudentViewModel(api, null, (content, name) =>
        {
            savedBytes = content;
            savedName = name;
            return Task.FromResult(true);
        });
        await vm.InitializationTask;

        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 26));
        vm.SelectedGroup = vm.Groups.Single(g => g.Id == 5);

        await vm.DownloadPdfCommand.ExecuteAsync(null);

        await api.Received(1).DownloadSchedulePdfAsync(7, new DateTime(2026, 12, 26), 5, null);
        Assert.Equal(pdfBytes, savedBytes);
        Assert.Equal("расписание-101-2026-12-26.pdf", savedName);
        Assert.Equal(pdfBytes, vm.LastDownloadedPdf);
        Assert.True(vm.HasPdfStatus);
        Assert.False(vm.HasPdfError);
        Assert.False(vm.IsDownloadingPdf);
    }

    [Fact]
    public async Task DownloadPdfCommand_WithoutSelectedGroup_RequestsAllGroupsAndUsesDefaultFileName()
    {
        var corpus = new CorpusDto { Id = 3, NameCorpus = "Корпус" };
        var api = Substitute.For<IApiClient>();
        api.GetCorpusesAsync().Returns(new List<CorpusDto> { corpus });
        api.GetGroupsAsync(3).Returns(new List<GroupDto>());
        api.GetCorpusScheduleAsync(3, Arg.Any<DateTime>(), Arg.Any<int?>())
            .Returns(new CorpusScheduleDto { CorpusId = 3 });
        api.DownloadSchedulePdfAsync(3, Arg.Any<DateTime>(), Arg.Any<int?>(), Arg.Any<int?>())
            .Returns(SchedulePdfResult.Ok(new byte[] { 0x25, 0x50, 0x44, 0x46 }));

        string? savedName = null;
        var vm = new StudentViewModel(api, null, (_, name) =>
        {
            savedName = name;
            return Task.FromResult(true);
        });
        await vm.InitializationTask;

        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 26));
        await vm.DownloadPdfCommand.ExecuteAsync(null);

        await api.Received(1).DownloadSchedulePdfAsync(3, new DateTime(2026, 12, 26), null, null);
        Assert.Equal("расписание-2026-12-26.pdf", savedName);
    }

    [Fact]
    public async Task DownloadPdfCommand_WhenApiFails_ShowsErrorAndDoesNotSave()
    {
        var corpus = new CorpusDto { Id = 7, NameCorpus = "Главный корпус" };
        var api = Substitute.For<IApiClient>();
        api.GetCorpusesAsync().Returns(new List<CorpusDto> { corpus });
        api.GetGroupsAsync(7).Returns(new List<GroupDto>());
        api.GetCorpusScheduleAsync(7, Arg.Any<DateTime>(), Arg.Any<int?>())
            .Returns(new CorpusScheduleDto { CorpusId = 7 });
        api.DownloadSchedulePdfAsync(7, Arg.Any<DateTime>(), Arg.Any<int?>(), Arg.Any<int?>())
            .Returns(SchedulePdfResult.Fail("Сервер недоступен"));

        var saved = false;
        var vm = new StudentViewModel(api, null, (_, _) =>
        {
            saved = true;
            return Task.FromResult(true);
        });
        await vm.InitializationTask;

        await vm.DownloadPdfCommand.ExecuteAsync(null);

        Assert.True(vm.HasPdfError);
        Assert.Equal("Сервер недоступен", vm.PdfErrorMessage);
        Assert.Null(vm.LastDownloadedPdf);
        Assert.False(saved);
        Assert.False(vm.IsDownloadingPdf);
    }

    [Fact]
    public async Task DownloadPdfCommand_WhenSaveCancelled_ReportsCancellation()
    {
        var corpus = new CorpusDto { Id = 7, NameCorpus = "Главный корпус" };
        var api = Substitute.For<IApiClient>();
        api.GetCorpusesAsync().Returns(new List<CorpusDto> { corpus });
        api.GetGroupsAsync(7).Returns(new List<GroupDto>());
        api.GetCorpusScheduleAsync(7, Arg.Any<DateTime>(), Arg.Any<int?>())
            .Returns(new CorpusScheduleDto { CorpusId = 7 });
        api.DownloadSchedulePdfAsync(7, Arg.Any<DateTime>(), Arg.Any<int?>(), Arg.Any<int?>())
            .Returns(SchedulePdfResult.Ok(new byte[] { 0x25, 0x50, 0x44, 0x46 }));

        var vm = new StudentViewModel(api, null, (_, _) => Task.FromResult(false));
        await vm.InitializationTask;

        await vm.DownloadPdfCommand.ExecuteAsync(null);

        Assert.False(vm.HasPdfError);
        Assert.Equal("Сохранение файла отменено.", vm.PdfStatusMessage);
    }

    [Theory]
    [InlineData(null, "расписание-2026-12-26.pdf")]
    [InlineData("101", "расписание-101-2026-12-26.pdf")]
    [InlineData(" 101/А ", "расписание-101-А-2026-12-26.pdf")]
    public void BuildPdfFileName_ProducesMeaningfulName(string? group, string expected)
    {
        Assert.Equal(expected, StudentViewModel.BuildPdfFileName(new DateTime(2026, 12, 26), group));
    }

    private static StudentViewModel NewViewModel()
    {
        var api = Substitute.For<IApiClient>();
        api.GetCorpusesAsync().Returns(new List<CorpusDto>());
        return new StudentViewModel(api);
    }
}
