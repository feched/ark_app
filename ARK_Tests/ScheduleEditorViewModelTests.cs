using ark_app.Models;
using ark_app.Services;
using ark_app.ViewModels;
using NSubstitute;

namespace ARK_Tests;

public class ScheduleEditorViewModelTests
{
    [Fact]
    public async Task Save_WithoutRequiredFields_ShowsValidationError()
    {
        var vm = NewViewModel();
        vm.IsEditorOpen = true;

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Заполните все поля урока.", vm.ErrorMessage);
        Assert.True(vm.HasError);
        Assert.True(vm.IsEditorOpen);
    }

    [Fact]
    public async Task Save_WhenServerReportsConflicts_ShowsThemAndKeepsEditorOpen()
    {
        var api = Substitute.For<IApiClient>();
        var vm = NewViewModel(api);
        FillRequiredFields(vm);
        vm.IsEditorOpen = true;

        api.CreateScheduleEntryAsync(Arg.Any<ScheduleEntryRequest>())
            .Returns(ScheduleSaveResult.Fail(
                "Конфликт расписания",
                new List<string> { "Преподаватель уже занят в это время" }));

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.True(vm.HasConflict);
        Assert.Contains("Преподаватель уже занят", vm.ConflictMessage);
        Assert.True(vm.IsEditorOpen);
        Assert.False(vm.IsSaving);
        await api.Received(1).CreateScheduleEntryAsync(Arg.Any<ScheduleEntryRequest>());
    }

    [Fact]
    public async Task Save_WhenServerSucceeds_ClosesEditorAndReloadsWeek()
    {
        var api = Substitute.For<IApiClient>();
        var vm = NewViewModel(api);
        FillRequiredFields(vm);
        vm.IsEditorOpen = true;

        api.CreateScheduleEntryAsync(Arg.Any<ScheduleEntryRequest>()).Returns(ScheduleSaveResult.Ok());

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.False(vm.IsEditorOpen);
        Assert.Equal("Урок сохранён.", vm.StatusMessage);
        Assert.False(vm.HasConflict);
        Assert.False(vm.IsSaving);
        await api.Received().GetGroupScheduleAsync(
            Arg.Any<int>(), Arg.Any<DateTime?>(), Arg.Any<int?>());
    }

    [Fact]
    public async Task Save_WhenRequestThrows_ShowsNetworkError()
    {
        var api = Substitute.For<IApiClient>();
        var vm = NewViewModel(api);
        FillRequiredFields(vm);
        vm.IsEditorOpen = true;

        api.CreateScheduleEntryAsync(Arg.Any<ScheduleEntryRequest>())
            .Returns(Task.FromException<ScheduleSaveResult>(new HttpRequestException("offline")));

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Не удалось сохранить урок. Проверьте подключение к API.", vm.ErrorMessage);
        Assert.True(vm.IsEditorOpen);
        Assert.False(vm.IsSaving);
    }

    [Fact]
    public void WeekCommands_ShiftSelectedDateBySevenDays()
    {
        var vm = NewViewModel();
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 2));

        vm.NextWeekCommand.Execute(null);
        Assert.Equal(new DateTime(2026, 12, 9), vm.SelectedDate!.Value.Date);

        vm.PreviousWeekCommand.Execute(null);
        Assert.Equal(new DateTime(2026, 12, 2), vm.SelectedDate!.Value.Date);
    }

    private static ScheduleEditorViewModel NewViewModel(IApiClient? api = null) =>
        new(api ?? Substitute.For<IApiClient>());

    private static void FillRequiredFields(ScheduleEditorViewModel vm)
    {
        vm.SelectedGroup = new GroupDto { Id = 1, NumberGroup = "101", CorpusId = 1 };
        vm.SelectedLesson = new ScheduleLessonDto { Id = 1, Number = 1 };
        vm.SelectedDiscipline = new DisciplineDto { Id = 1, NameDiscipline = "Математика" };
        vm.SelectedTeacher = new TeacherDto { Id = 1, FullName = "Иванова Е. А." };
        vm.SelectedCabinet = new CabinetDto { Id = 1, NumCab = "101" };
        vm.SelectedDay = vm.DayOptions.First();
    }
}
