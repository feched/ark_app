using ark_app.Models;
using ark_app.Services;
using ark_app.ViewModels;
using NSubstitute;
using System.Collections.ObjectModel;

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
    public async Task Save_WhenServerSucceeds_ClosesEditor()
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
    public void OpenGenerator_UsesCurrentGroupAndSemester()
    {
        var vm = NewViewModel();
        vm.SelectedGroup = new GroupDto { Id = 5, NumberGroup = "202" };
        vm.SelectedSemester = 3;

        vm.OpenGeneratorCommand.Execute(null);

        Assert.True(vm.IsGeneratorOpen);
        Assert.Same(vm.SelectedGroup, vm.GeneratorGroup);
        Assert.Equal(3, vm.GeneratorSemester);
    }

    [Fact]
    public async Task GenerateDraft_FillsPreviewAndFailureList()
    {
        var api = Substitute.For<IApiClient>();
        var vm = NewViewModel(api);
        vm.GeneratorGroup = new GroupDto { Id = 1, NumberGroup = "101" };
        vm.GeneratorSemester = 1;
        vm.IsGeneratorOpen = true;

        api.GenerateScheduleDraftAsync(1, 1).Returns(ScheduleDraftResult.Ok(new ScheduleDraftDto
        {
            GroupId = 1,
            GroupNumber = "101",
            SemesterNumber = 1,
            GeneratedLessons = new List<GeneratedLessonDto>
            {
                new()
                {
                    DayOfWeek = 1,
                    LessonNumber = 1,
                    Discipline = "Математика",
                    Cabinet = "214",
                    GroupId = 1,
                    SemesterNumber = 1
                }
            },
            FailedLessons = new List<GeneratedLessonFailureDto>
            {
                new()
                {
                    Discipline = "Физика",
                    RequiredLessons = 3,
                    PlacedLessons = 1,
                    Reason = "нет свободных аудиторий"
                }
            }
        }));

        await vm.GenerateDraftCommand.ExecuteAsync(null);

        Assert.True(vm.HasDraftPreview);
        var lesson = Assert.Single(vm.GeneratedLessons);
        Assert.Contains("Математика", lesson.PreviewText);
        Assert.True(vm.HasFailedLessons);
        Assert.Contains("Физика", Assert.Single(vm.FailedLessons).Summary);
        Assert.False(vm.IsGenerating);
    }

    [Fact]
    public async Task GenerateDraft_WhenServerFails_ShowsErrorAndKeepsModalOpen()
    {
        var api = Substitute.For<IApiClient>();
        var vm = NewViewModel(api);
        vm.GeneratorGroup = new GroupDto { Id = 1, NumberGroup = "101" };
        vm.IsGeneratorOpen = true;

        api.GenerateScheduleDraftAsync(1, 1)
            .Returns(ScheduleDraftResult.Fail("Учебный план группы не найден"));

        await vm.GenerateDraftCommand.ExecuteAsync(null);

        Assert.True(vm.HasGeneratorError);
        Assert.Contains("Учебный план", vm.GeneratorError);
        Assert.True(vm.IsGeneratorOpen);
        Assert.False(vm.HasDraftPreview);
    }

    [Fact]
    public async Task SaveDraft_WhenSucceeds_ClosesGenerator()
    {
        var api = Substitute.For<IApiClient>();
        var vm = NewViewModel(api);
        vm.GeneratorGroup = new GroupDto { Id = 1, NumberGroup = "101" };
        vm.GeneratorSemester = 1;
        vm.IsGeneratorOpen = true;
        vm.GeneratedLessons.Add(new GeneratedLessonDto
        {
            DayOfWeek = 1,
            LessonId = 1,
            DisciplineId = 1,
            TeacherId = 1,
            CabinetId = 1,
            GroupId = 1,
            SemesterNumber = 1
        });

        api.SaveScheduleDraftAsync(Arg.Any<List<ScheduleEntryRequest>>())
            .Returns(ScheduleSaveResult.Ok());

        await vm.SaveDraftCommand.ExecuteAsync(null);

        Assert.False(vm.IsGeneratorOpen);
        Assert.False(vm.IsSavingDraft);
        Assert.Contains("Черновик сохранён", vm.StatusMessage ?? string.Empty);
    }

    [Fact]
    public async Task Save_WhenHoursExceedPlan_SavesAndShowsWarning()
    {
        var api = Substitute.For<IApiClient>();
        var vm = NewViewModel(api);
        FillRequiredFields(vm);
        vm.IsEditorOpen = true;

        api.CreateScheduleEntryAsync(Arg.Any<ScheduleEntryRequest>())
            .Returns(ScheduleSaveResult.Ok(new List<string>
            {
                "У группы 101 общее количество часов превысило 36 ч: в расписании 38 ч."
            }));

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.False(vm.IsEditorOpen);
        Assert.True(vm.HasWarning);
        Assert.Contains("36 ч", vm.WarningMessage ?? string.Empty);
    }

    [Fact]
    public async Task SaveDraft_WhenHoursExceedPlan_SavesAndShowsWarning()
    {
        var api = Substitute.For<IApiClient>();
        var vm = NewViewModel(api);
        vm.GeneratorGroup = new GroupDto { Id = 1, NumberGroup = "101" };
        vm.GeneratorSemester = 1;
        vm.IsGeneratorOpen = true;
        vm.GeneratedLessons.Add(new GeneratedLessonDto
        {
            DayOfWeek = 1,
            LessonId = 1,
            DisciplineId = 1,
            TeacherId = 1,
            CabinetId = 1,
            GroupId = 1,
            SemesterNumber = 1
        });

        api.SaveScheduleDraftAsync(Arg.Any<List<ScheduleEntryRequest>>())
            .Returns(ScheduleSaveResult.Ok(new List<string>
            {
                "У группы 101 общее количество часов превысило 36 ч: в расписании 38 ч."
            }));

        await vm.SaveDraftCommand.ExecuteAsync(null);

        Assert.False(vm.IsGeneratorOpen);
        Assert.True(vm.HasWarning);
        Assert.Contains("36 ч", vm.WarningMessage ?? string.Empty);
    }

    [Fact]
    public void DayCommands_ShiftSelectedDateByOneDay()
    {
        var vm = NewViewModel();
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 2));

        vm.NextDayCommand.Execute(null);
        Assert.Equal(new DateTime(2026, 12, 3), vm.SelectedDate!.Value.Date);

        vm.PreviousDayCommand.Execute(null);
        Assert.Equal(new DateTime(2026, 12, 2), vm.SelectedDate!.Value.Date);
    }

    [Fact]
    public void GroupColumnsChange_NotifiesHeaderColumnCount()
    {
        var vm = NewViewModel();
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        vm.GroupColumns = new ObservableCollection<ScheduleEditorGroupViewModel>
        {
            new() { GroupId = 1, NumberGroup = "100", CourseName = "1 курс" },
            new() { GroupId = 2, NumberGroup = "102", CourseName = "1 курс" }
        };

        Assert.Equal(2, vm.GroupColumnCountSafe);
        Assert.Contains(nameof(ScheduleEditorViewModel.GroupColumnCountSafe), raised);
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
    }
}
