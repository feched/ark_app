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
    public void OpenGenerator_UsesCurrentGroupAndDerivedSemester()
    {
        var vm = NewViewModel();
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 10));
        vm.SelectedGroup = new GroupDto
        {
            Id = 8,
            NumberGroup = "202",
            CourseId = 2,
            CourseName = "2 курс"
        };

        vm.OpenGeneratorCommand.Execute(null);

        Assert.True(vm.IsGeneratorOpen);
        Assert.Same(vm.SelectedGroup, vm.GeneratorGroup);
        Assert.Equal(3, vm.GeneratorSemester);
    }

    [Theory]
    [InlineData("1 курс", 1, 1)]
    [InlineData("2 курс", 2, 3)]
    [InlineData("4 курс", 4, 7)]
    [InlineData("", 2, 3)]
    [InlineData("", 0, 1)]
    public void ResolveSemester_MapsGroupCourseToFirstSemester(
        string courseName, int courseId, int expected)
    {
        var group = new GroupDto { CourseId = courseId, CourseName = courseName };

        // Сентябрь — первая половина учебного года, семестр нечётный.
        Assert.Equal(expected, ScheduleEditorViewModel.ResolveSemester(group, new DateTime(2026, 9, 15)));
    }

    [Fact]
    public async Task CorpusSchedule_LoadsWithoutSemesterFilter()
    {
        var api = Substitute.For<IApiClient>();
        api.GetCorpusesAsync().Returns(new List<CorpusDto> { new() { Id = 3, NameCorpus = "Корпус" } });
        api.GetDisciplinesAsync().Returns(new List<DisciplineDto>());
        api.GetTeachersAsync().Returns(new List<TeacherDto>());
        api.GetGroupsAsync(3).Returns(new List<GroupDto>());
        api.GetLessonsAsync(3).Returns(new List<ScheduleLessonDto>());
        api.GetLookupCabinetsAsync(3).Returns(new List<CabinetDto>());
        var requestedSemester = new TaskCompletionSource<int?>();
        api.GetCorpusScheduleAsync(3, Arg.Any<DateTime>(), Arg.Any<int?>())
            .Returns(call =>
            {
                requestedSemester.TrySetResult(call.ArgAt<int?>(2));
                return Task.FromResult<CorpusScheduleDto?>(new CorpusScheduleDto
                {
                    CorpusId = 3,
                    Lessons = new List<ScheduleLessonDto>(),
                    Groups = new List<CorpusScheduleGroupDto>()
                });
            });

        var vm = NewViewModel(api);
        var semester = await requestedSemester.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Null(semester);
    }

    [Fact]
    public async Task GenerateDraft_FillsPreviewAndFailureList()
    {
        var api = Substitute.For<IApiClient>();
        var vm = NewViewModel(api);
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 10));
        vm.GeneratorGroup = new GroupDto { Id = 1, NumberGroup = "101" };
        vm.IsGeneratorOpen = true;

        api.GenerateScheduleDraftAsync(1, 1, Arg.Any<DateTime?>()).Returns(ScheduleDraftResult.Ok(new ScheduleDraftDto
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
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 10));
        vm.GeneratorGroup = new GroupDto { Id = 1, NumberGroup = "101" };
        vm.IsGeneratorOpen = true;

        api.GenerateScheduleDraftAsync(1, 1, Arg.Any<DateTime?>())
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
    public async Task Save_WithLessonCount_CreatesConsecutiveLessonsForSelectedDate()
    {
        var api = Substitute.For<IApiClient>();
        api.CreateScheduleEntryAsync(Arg.Any<ScheduleEntryRequest>())
            .Returns(ScheduleSaveResult.Ok());

        var vm = NewViewModel(api);
        FillRequiredFields(vm);
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 10));
        vm.Lessons = new System.Collections.ObjectModel.ObservableCollection<ScheduleLessonDto>
        {
            new() { Id = 1, Number = 1 },
            new() { Id = 2, Number = 2 },
            new() { Id = 3, Number = 3 }
        };
        vm.SelectedLesson = vm.Lessons[0];
        vm.LessonCount = 3;
        vm.IsEditorOpen = true;

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Создано уроков: 3.", vm.StatusMessage);
        Assert.False(vm.IsEditorOpen);
        await api.Received(3).CreateScheduleEntryAsync(
            Arg.Is<ScheduleEntryRequest>(request =>
                request.Date == new DateOnly(2026, 12, 10)));
    }

    [Fact]
    public async Task Continue_DuplicatesEntryToNextFreeLessonOfSameGroup()
    {
        var api = Substitute.For<IApiClient>();
        api.CreateScheduleEntryAsync(Arg.Any<ScheduleEntryRequest>())
            .Returns(ScheduleSaveResult.Ok());

        var vm = NewViewModel(api);
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 10));

        var source = new ScheduleEditorCellViewModel(vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            DayOfWeek = 4,
            GroupId = 1,
            GroupNumber = "101",
            Lesson = new ScheduleLessonDto { Id = 1, Number = 1 },
            Entry = new ScheduleEntryDto
            {
                Id = 10,
                DisciplineId = 3,
                TeacherId = 4,
                CabinetId = 5,
                SemesterNumber = 2
            }
        };
        var target = new ScheduleEditorCellViewModel(vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            DayOfWeek = 4,
            GroupId = 1,
            GroupNumber = "101",
            Lesson = new ScheduleLessonDto { Id = 2, Number = 2 }
        };

        vm.Rows = new System.Collections.ObjectModel.ObservableCollection<ScheduleEditorRowViewModel>
        {
            new() { LessonNumber = 1, Cells = new List<ScheduleEditorCellViewModel> { source } },
            new() { LessonNumber = 2, Cells = new List<ScheduleEditorCellViewModel> { target } }
        };

        source.ContinueCommand.Execute(null);
        await Task.Delay(100);

        await api.Received(1).CreateScheduleEntryAsync(
            Arg.Is<ScheduleEntryRequest>(request =>
                request.GroupId == 1 &&
                request.LessonId == 2 &&
                request.TeacherId == 4 &&
                request.CabinetId == 5 &&
                request.DisciplineId == 3 &&
                request.SemesterNumber == 2));
    }

    [Fact]
    public void DisciplineText_ExactName_SelectsDisciplineFromCatalog()
    {
        var vm = NewViewModel();
        var math = new DisciplineDto { Id = 1, NameDiscipline = "Математика" };
        var physics = new DisciplineDto { Id = 2, NameDiscipline = "Физика" };
        vm.Disciplines = new System.Collections.ObjectModel.ObservableCollection<DisciplineDto>
        {
            math, physics
        };
        vm.SelectedDiscipline = math;

        // Пользователь ввёл полное название, но не кликнул подсказку.
        vm.DisciplineText = "физика";

        Assert.Same(physics, vm.SelectedDiscipline);
    }

    [Fact]
    public async Task Save_WithPartialDisciplineText_DoesNotSaveWrongDiscipline()
    {
        var api = Substitute.For<IApiClient>();
        var vm = NewViewModel(api);
        FillRequiredFields(vm);
        vm.Disciplines = new System.Collections.ObjectModel.ObservableCollection<DisciplineDto>
        {
            new() { Id = 1, NameDiscipline = "Математика" },
            new() { Id = 2, NameDiscipline = "Физика" }
        };
        vm.DisciplineText = "Мате";
        vm.IsEditorOpen = true;

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Выберите дисциплину из списка.", vm.ErrorMessage);
        Assert.True(vm.IsEditorOpen);
        await api.DidNotReceive().CreateScheduleEntryAsync(Arg.Any<ScheduleEntryRequest>());
    }

    [Fact]
    public async Task DeleteLesson_Confirmed_RemovesEntryAndClosesEditor()
    {
        var api = Substitute.For<IApiClient>();
        var vm = NewViewModel(api);
        vm.Disciplines = new System.Collections.ObjectModel.ObservableCollection<DisciplineDto>
        {
            new() { Id = 3, NameDiscipline = "Математика" }
        };
        vm.Teachers = new System.Collections.ObjectModel.ObservableCollection<TeacherDto>
        {
            new() { Id = 4, FullName = "Иванова Е. А." }
        };
        vm.Cabinets = new System.Collections.ObjectModel.ObservableCollection<CabinetDto>
        {
            new() { Id = 5, NumCab = "12" }
        };
        vm.Groups = new System.Collections.ObjectModel.ObservableCollection<GroupDto>
        {
            new() { Id = 1, NumberGroup = "102" }
        };
        vm.Lessons = new System.Collections.ObjectModel.ObservableCollection<ScheduleLessonDto>
        {
            new() { Id = 1, Number = 1 }
        };

        var cell = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            GroupId = 1,
            GroupNumber = "102",
            Lesson = new ScheduleLessonDto { Id = 1, Number = 1 },
            Entry = new ScheduleEntryDto
            {
                Id = 77,
                DisciplineId = 3,
                Discipline = "Математика",
                TeacherId = 4,
                CabinetId = 5
            }
        };

        vm.EditCell(cell);
        api.DeleteScheduleEntryAsync(77).Returns(ApiResult.Ok());

        vm.RequestDeleteLessonCommand.Execute(null);
        Assert.True(vm.IsDeleteConfirmOpen);
        Assert.Contains("Математика", vm.DeleteSummary);

        await vm.ConfirmDeleteLessonCommand.ExecuteAsync(null);

        Assert.False(vm.IsDeleteConfirmOpen);
        Assert.False(vm.IsEditorOpen);
        await api.Received(1).DeleteScheduleEntryAsync(77);
    }

    [Fact]
    public void RequestDeleteLesson_ForNewLesson_DoesNothing()
    {
        var vm = NewViewModel();
        vm.IsEditorOpen = true;
        vm.IsEditing = false;

        vm.RequestDeleteLessonCommand.Execute(null);

        Assert.False(vm.IsDeleteConfirmOpen);
    }

    [Fact]
    public async Task Save_WhenSubgroupsEnabledWithoutSubgroup_ShowsValidationError()
    {
        var api = Substitute.For<IApiClient>();
        var vm = NewViewModel(api);
        FillRequiredFields(vm);
        vm.IsEditorOpen = true;
        vm.IsLessonBySubgroups = true;
        vm.SelectedSubgroup = null;

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Выберите подгруппу или отключите урок по подгруппам.", vm.ErrorMessage);
        Assert.True(vm.IsEditorOpen);
        await api.DidNotReceive().CreateScheduleEntryAsync(Arg.Any<ScheduleEntryRequest>());
    }

    [Fact]
    public async Task Save_WhenSubgroupsEnabled_SendsSelectedSubgroupId()
    {
        var api = Substitute.For<IApiClient>();
        var vm = NewViewModel(api);
        FillRequiredFields(vm);
        vm.IsEditorOpen = true;
        vm.IsLessonBySubgroups = true;
        vm.SelectedSubgroup = new SubgroupDto { Id = 7, GroupId = 1, NumberSubgroup = "2" };

        api.CreateScheduleEntryAsync(Arg.Any<ScheduleEntryRequest>()).Returns(ScheduleSaveResult.Ok());

        await vm.SaveCommand.ExecuteAsync(null);

        await api.Received(1).CreateScheduleEntryAsync(
            Arg.Is<ScheduleEntryRequest>(r => r.SubgroupId == 7));
        Assert.False(vm.IsEditorOpen);
    }

    [Fact]
    public void AddSecondSubgroup_OpensNewLessonWithUnusedSubgroupSelected()
    {
        var api = Substitute.For<IApiClient>();
        api.GetSubgroupsAsync(1).Returns(new List<SubgroupDto>
        {
            new() { Id = 10, GroupId = 1, NumberSubgroup = "1" },
            new() { Id = 11, GroupId = 1, NumberSubgroup = "2" }
        });
        var vm = NewViewModel(api);
        vm.Disciplines.Add(new DisciplineDto { Id = 1, NameDiscipline = "Математика" });
        vm.SelectedGroup = new GroupDto { Id = 1, NumberGroup = "101" };
        vm.SelectedLesson = new ScheduleLessonDto { Id = 1, Number = 1 };

        var cell = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            GroupId = 1,
            GroupNumber = "101",
            Lesson = new ScheduleLessonDto { Id = 1, Number = 1 },
            Entries = new List<ScheduleEntryDto>
            {
                new()
                {
                    Id = 7, Discipline = "Математика", DisciplineId = 1,
                    SubgroupId = 10, SubgroupNumber = "1",
                    Teacher = "Иванова Е. А.", TeacherId = 1,
                    Cabinet = "101", CabinetId = 1
                }
            }
        };
        cell.InitializeEntryLines();

        vm.EditEntry(cell, cell.Entries[0]);
        Assert.True(vm.CanAddSecondSubgroup);

        vm.AddSecondSubgroupCommand.Execute(null);

        Assert.False(vm.IsEditing);
        Assert.True(vm.IsLessonBySubgroups);
        Assert.Equal("Новый урок (вторая подгруппа)", vm.EditorTitle);
        Assert.Equal(11, vm.SelectedSubgroup?.Id);
        Assert.Equal(1, vm.SelectedDiscipline?.Id);
        Assert.True(vm.IsEditorOpen);
    }

    [Fact]
    public void Cell_WithParallelSubgroupEntries_ShowsBothLines()
    {
        var vm = NewViewModel();
        var cell = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            GroupId = 1,
            GroupNumber = "101",
            Lesson = new ScheduleLessonDto { Id = 1, Number = 1 },
            Entries = new List<ScheduleEntryDto>
            {
                new()
                {
                    Id = 1, Discipline = "Математика", DisciplineId = 1,
                    SubgroupId = 10, SubgroupNumber = "1",
                    Teacher = "Иванова Е. А.", TeacherId = 1,
                    Cabinet = "101", CabinetId = 1
                },
                new()
                {
                    Id = 2, Discipline = "Информатика", DisciplineId = 2,
                    SubgroupId = 11, SubgroupNumber = "2",
                    Teacher = "Петров А. В.", TeacherId = 2,
                    Cabinet = "102", CabinetId = 2
                }
            }
        };
        cell.InitializeEntryLines();

        Assert.True(cell.HasEntry);
        Assert.True(cell.HasMultipleEntries);
        Assert.Equal(2, cell.EntryLines.Count);
        Assert.Contains(cell.EntryLines, line => line.Discipline.Contains("(Подгруппа 1)"));
        Assert.Contains(cell.EntryLines, line => line.Discipline.Contains("(Подгруппа 2)"));
    }

    [Fact]
    public async Task Save_ForSecondCourseGroup_SendsDerivedSemester()
    {
        var api = Substitute.For<IApiClient>();
        var vm = NewViewModel(api);
        api.GetTeachersAsync(Arg.Any<int?>(), Arg.Any<int?>(), Arg.Any<int?>(),
                Arg.Any<string?>(), Arg.Any<int?>())
            .Returns(new List<TeacherDto> { new() { Id = 1, FullName = "Иванова Е. А." } });
        FillRequiredFields(vm);
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 10));
        vm.SelectedGroup = new GroupDto
        {
            Id = 8,
            NumberGroup = "202",
            CorpusId = 1,
            CourseId = 2,
            CourseName = "2 курс"
        };
        vm.IsEditorOpen = true;

        api.CreateScheduleEntryAsync(Arg.Any<ScheduleEntryRequest>())
            .Returns(ScheduleSaveResult.Ok());

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Null(vm.ErrorMessage);
        await api.Received(1).CreateScheduleEntryAsync(
            Arg.Is<ScheduleEntryRequest>(request =>
                request.GroupId == 8 && request.SemesterNumber == 3));
    }

    [Fact]
    public async Task Save_WhenEditingEntry_PreservesItsSemester()
    {
        var api = Substitute.For<IApiClient>();
        var vm = NewViewModel(api);
        vm.Groups = new System.Collections.ObjectModel.ObservableCollection<GroupDto>
        {
            new() { Id = 8, NumberGroup = "202", CourseId = 2, CourseName = "2 курс" }
        };
        vm.Lessons = new System.Collections.ObjectModel.ObservableCollection<ScheduleLessonDto>
        {
            new() { Id = 1, Number = 1 }
        };
        vm.Disciplines = new System.Collections.ObjectModel.ObservableCollection<DisciplineDto>
        {
            new() { Id = 3, NameDiscipline = "Математика" }
        };
        vm.Teachers = new System.Collections.ObjectModel.ObservableCollection<TeacherDto>
        {
            new() { Id = 4, FullName = "Иванова Е. А." }
        };
        vm.Cabinets = new System.Collections.ObjectModel.ObservableCollection<CabinetDto>
        {
            new() { Id = 5, NumCab = "101" }
        };

        var cell = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            GroupId = 8,
            GroupNumber = "202",
            Lesson = new ScheduleLessonDto { Id = 1, Number = 1 },
            Entry = new ScheduleEntryDto
            {
                Id = 77,
                DisciplineId = 3,
                TeacherId = 4,
                CabinetId = 5,
                SemesterNumber = 4
            }
        };

        api.UpdateScheduleEntryAsync(77, Arg.Any<ScheduleEntryRequest>())
            .Returns(ScheduleSaveResult.Ok());

        vm.EditCell(cell);
        await vm.SaveCommand.ExecuteAsync(null);

        await api.Received(1).UpdateScheduleEntryAsync(77,
            Arg.Is<ScheduleEntryRequest>(request => request.SemesterNumber == 4));
    }

    [Fact]
    public async Task Paste_IntoSecondCourseGroup_UsesTargetGroupSemester()
    {
        var api = Substitute.For<IApiClient>();
        var vm = NewViewModel(api);
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 10));
        vm.Groups = new System.Collections.ObjectModel.ObservableCollection<GroupDto>
        {
            new() { Id = 8, NumberGroup = "202", CourseId = 2, CourseName = "2 курс" }
        };

        var source = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            GroupId = 1,
            GroupNumber = "102",
            Lesson = new ScheduleLessonDto { Id = 1, Number = 1 },
            Entry = new ScheduleEntryDto
            {
                Id = 10,
                DisciplineId = 3,
                Discipline = "Математика",
                TeacherId = 4,
                Teacher = "Иванова Е. А.",
                CabinetId = 5,
                Cabinet = "101"
            }
        };
        var target = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            GroupId = 8,
            GroupNumber = "202",
            Lesson = new ScheduleLessonDto { Id = 2, Number = 2 }
        };

        api.CreateScheduleEntryAsync(Arg.Any<ScheduleEntryRequest>())
            .Returns(ScheduleSaveResult.Ok());

        vm.CopyCell(source);
        vm.PasteCell(target);
        await vm.ConfirmPasteCommand.ExecuteAsync(null);

        await api.Received(1).CreateScheduleEntryAsync(
            Arg.Is<ScheduleEntryRequest>(request =>
                request.GroupId == 8 && request.LessonId == 2 && request.SemesterNumber == 3));
    }

    [Fact]
    public async Task LoadTeachers_FiltersBySubgroupPracticeAndWholeGroupTheory()
    {
        var api = Substitute.For<IApiClient>();
        var theoryTeacher = new TeacherDto { Id = 1, FullName = "Иванова Е. А." };
        var practiceTeacher = new TeacherDto { Id = 2, FullName = "Петров А. В." };
        var calls = new List<(int? DisciplineId, int? GroupId, int? SubgroupId, string? LessonType, int? Semester)>();

        api.GetTeachersAsync(
                Arg.Any<int?>(), Arg.Any<int?>(), Arg.Any<int?>(), Arg.Any<string?>(),
                Arg.Any<int?>())
            .Returns(call =>
            {
                var disciplineId = call.ArgAt<int?>(0);
                var groupId = call.ArgAt<int?>(1);
                var subgroupId = call.ArgAt<int?>(2);
                var lessonType = call.ArgAt<string?>(3);
                var semester = call.ArgAt<int?>(4);
                calls.Add((disciplineId, groupId, subgroupId, lessonType, semester));
                if (lessonType == "Practice" && subgroupId == 11)
                    return Task.FromResult<List<TeacherDto>?>(new List<TeacherDto> { practiceTeacher });
                if (lessonType == "Theory")
                    return Task.FromResult<List<TeacherDto>?>(new List<TeacherDto> { theoryTeacher });
                return Task.FromResult<List<TeacherDto>?>(new List<TeacherDto>());
            });

        var vm = NewViewModel(api);
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 10));
        await Task.Delay(30);
        vm.SelectedGroup = new GroupDto { Id = 1, NumberGroup = "101" };
        vm.IsLessonBySubgroups = true;
        vm.SelectedSubgroup = new SubgroupDto { Id = 11, GroupId = 1, NumberSubgroup = "1" };
        vm.SelectedDiscipline = new DisciplineDto { Id = 1, NameDiscipline = "Математика" };

        await WaitUntilAsync(() =>
            calls.Any(c => c.LessonType == "Practice" && c.SubgroupId == 11) &&
            vm.Teachers.Count == 1 &&
            vm.SelectedTeacher?.Id == practiceTeacher.Id);

        Assert.Equal(new[] { practiceTeacher }, vm.Teachers);
        Assert.Same(practiceTeacher, vm.SelectedTeacher);
        Assert.Null(vm.TeacherAvailabilityMessage);
        Assert.Contains(calls, c =>
            c.DisciplineId == 1 && c.GroupId == 1 && c.SubgroupId == 11 &&
            c.LessonType == "Practice" && c.Semester == 1);

        vm.IsLessonBySubgroups = false;
        await WaitUntilAsync(() =>
            calls.Any(c => c.LessonType == "Theory" && c.SubgroupId == null) &&
            vm.SelectedTeacher?.Id == theoryTeacher.Id);

        Assert.Equal(new[] { theoryTeacher }, vm.Teachers);
        Assert.Contains(calls, c =>
            c.DisciplineId == 1 && c.GroupId == 1 && c.SubgroupId == null &&
            c.LessonType == "Theory" && c.Semester == 1);
    }

    [Fact]
    public async Task LoadTeachers_WhenNobodyBound_ShowsClearMessageInsteadOfEmptyList()
    {
        var api = Substitute.For<IApiClient>();
        api.GetTeachersAsync(
                Arg.Any<int?>(), Arg.Any<int?>(), Arg.Any<int?>(), Arg.Any<string?>(),
                Arg.Any<int?>())
            .Returns(Task.FromResult<List<TeacherDto>?>(new List<TeacherDto>()));

        var vm = NewViewModel(api);
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 10));
        await Task.Delay(30);
        vm.SelectedGroup = new GroupDto { Id = 1, NumberGroup = "101" };
        vm.IsLessonBySubgroups = true;
        vm.SelectedSubgroup = new SubgroupDto { Id = 11, GroupId = 1, NumberSubgroup = "1" };
        vm.SelectedDiscipline = new DisciplineDto { Id = 1, NameDiscipline = "Математика" };

        await WaitUntilAsync(() => vm.HasTeacherAvailabilityMessage);

        Assert.Contains("Преподаватель не закреплён в нагрузке", vm.TeacherAvailabilityMessage);
        Assert.Contains("подгруппы 1", vm.TeacherAvailabilityMessage);
        Assert.Contains("семестре 1", vm.TeacherAvailabilityMessage);
        Assert.Empty(vm.Teachers);
        Assert.Null(vm.SelectedTeacher);
    }

    // --- M16: практика и экзамен из контекстного меню группы ---

    [Fact]
    public async Task PlacePractice_FromGroupCommand_SendsPracticeAndReloadsDay()
    {
        var api = Substitute.For<IApiClient>();
        SetupEditorDay(api);
        api.PlaceScheduleSpecialAsync(Arg.Any<ScheduleSpecialRequest>())
            .Returns(ScheduleSpecialResult.Ok(new ScheduleSpecialPlacementDto
            {
                PlacedCount = 8,
                SkippedCount = 0,
                TotalCount = 8,
                Message = "Практика ПП: размещено 8 уроков"
            }));

        var vm = NewViewModel(api);
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 10));
        await WaitUntilAsync(() => vm.GroupColumns.Count == 1);
        var group = vm.GroupColumns[0];

        group.PlacePracticeCommand!.Execute("PP");

        await WaitUntilAsync(() => vm.StatusMessage == "Практика ПП: размещено 8 уроков.");
        await api.Received(1).PlaceScheduleSpecialAsync(Arg.Is<ScheduleSpecialRequest>(request =>
            request.GroupId == 7 &&
            request.Kind == "Practice" &&
            request.PracticeType == "PP" &&
            request.CabinetId == null &&
            request.SemesterNumber == 3 &&
            request.Date == new DateOnly(2026, 12, 10)));
    }

    [Fact]
    public async Task PlaceExam_FromGroupCommand_OpensCabinetDialogAndConfirmsWithExam()
    {
        var api = Substitute.For<IApiClient>();
        SetupEditorDay(api);
        api.PlaceScheduleSpecialAsync(Arg.Any<ScheduleSpecialRequest>())
            .Returns(ScheduleSpecialResult.Ok(new ScheduleSpecialPlacementDto
            {
                PlacedCount = 7,
                SkippedCount = 0,
                TotalCount = 7,
                Message = "Экзамен: размещено 7 уроков"
            }));

        var vm = NewViewModel(api);
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 10));
        await WaitUntilAsync(() => vm.GroupColumns.Count == 1);
        var group = vm.GroupColumns[0];

        group.PlaceExamCommand!.Execute(null);

        Assert.True(vm.IsExamDialogOpen);
        Assert.Equal(7, vm.ExamDialogGroupId);
        Assert.NotNull(vm.SelectedExamCabinet);
        Assert.Contains("101", vm.ExamDialogSummary);
        Assert.NotNull(vm.SelectedExamDiscipline);
        Assert.NotNull(vm.SelectedExamTeacher);
        Assert.Equal(2, vm.SelectedExamDiscipline!.Id);
        Assert.Equal(4, vm.SelectedExamTeacher!.Id);

        vm.SelectedExamCabinet = new CabinetDto { Id = 9, NumCab = "202" };
        await vm.ConfirmExamCommand.ExecuteAsync(null);

        await WaitUntilAsync(() => !vm.IsExamDialogOpen && vm.StatusMessage is not null);
        Assert.Contains("Экзамен", vm.StatusMessage);
        await api.Received(1).PlaceScheduleSpecialAsync(Arg.Is<ScheduleSpecialRequest>(request =>
            request.GroupId == 7 &&
            request.Kind == "Exam" &&
            request.CabinetId == 9 &&
            request.DisciplineId == 2 &&
            request.TeacherId == 4 &&
            request.AssistantIds != null &&
            request.AssistantIds.Count == 0 &&
            request.PracticeType == null &&
            request.SemesterNumber == 3));
    }

    [Fact]
    public async Task RemoveSpecial_FromGroupCommand_CallsDeleteForSelectedDate()
    {
        var api = Substitute.For<IApiClient>();
        SetupEditorDay(api);
        api.RemoveScheduleSpecialAsync(Arg.Any<DateOnly>(), Arg.Any<int>(), Arg.Any<string>())
            .Returns(ApiResult.Ok());

        var vm = NewViewModel(api);
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 10));
        await WaitUntilAsync(() => vm.GroupColumns.Count == 1);
        var group = vm.GroupColumns[0];

        group.RemoveExamCommand!.Execute(null);

        await WaitUntilAsync(() => vm.StatusMessage is not null);
        Assert.Contains("Экзамен убран", vm.StatusMessage);
        await api.Received(1).RemoveScheduleSpecialAsync(
            new DateOnly(2026, 12, 10), 7, "Exam");
    }

    [Fact]
    public async Task EditEntry_ForSpecialEntry_OpensSpecialEditorInsteadOfLessonEditor()
    {
        var api = Substitute.For<IApiClient>();
        SetupEditorDay(api);
        var vm = NewViewModel(api);
        await WaitUntilAsync(() => vm.GroupColumns.Count == 1);
        var cell = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            GroupId = 7,
            GroupNumber = "101",
            Lesson = new ScheduleLessonDto { Id = 11, Number = 3 }
        };

        vm.EditEntry(cell, new ScheduleEntryDto
        {
            Id = 55,
            GroupId = 7,
            IsSpecial = true,
            SpecialKind = "Practice",
            PracticeType = "UP",
            PracticeTypeName = "УП",
            SpecialLabel = "Практика · УП",
            Letter = "А",
            LessonNumber = 3
        });

        Assert.False(vm.IsEditorOpen);
        Assert.True(vm.IsPracticeDialogOpen);
        Assert.True(vm.IsEditingSpecial);
        Assert.Equal("Редактировать практику", vm.PracticeDialogTitle);
        Assert.Equal("Сохранить", vm.PracticeDialogSubmitLabel);
        Assert.Equal("UP", vm.SelectedPracticeType!.PracticeType);
    }

    [Fact]
    public async Task RequestDeleteCell_DeletesSingleLessonFromGridWithoutOpeningEditor()
    {
        var api = Substitute.For<IApiClient>();
        api.DeleteScheduleEntryAsync(77).Returns(ApiResult.Ok());
        var vm = NewViewModel(api);

        var entry = new ScheduleEntryDto { Id = 77, Discipline = "Математика", TeacherId = 4 };
        var cell = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            GroupId = 1,
            GroupNumber = "101",
            Lesson = new ScheduleLessonDto { Id = 1, Number = 2 },
            Entry = entry,
            Entries = new[] { entry }
        };

        Assert.True(cell.CanDelete);
        vm.RequestDeleteCell(cell);

        Assert.True(vm.IsDeleteConfirmOpen);
        Assert.False(vm.IsEditorOpen);
        Assert.Contains("Математика", vm.DeleteSummary);
        Assert.Contains("2 урок", vm.DeleteSummary);

        await vm.ConfirmDeleteLessonCommand.ExecuteAsync(null);

        Assert.False(vm.IsDeleteConfirmOpen);
        await api.Received(1).DeleteScheduleEntryAsync(77);
        Assert.Equal("Урок удалён.", vm.StatusMessage);
    }

    [Fact]
    public void Cell_CanDelete_OnlyForSingleRegularEntry()
    {
        var vm = NewViewModel();
        var special = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            Entries = new[]
            {
                new ScheduleEntryDto { Id = 1, IsSpecial = true, SpecialKind = "Exam", Letter = "Э", LessonNumber = 1 }
            }
        };
        var multiple = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            Entries = new[]
            {
                new ScheduleEntryDto { Id = 2, Discipline = "Математика" },
                new ScheduleEntryDto { Id = 3, Discipline = "Физика" }
            }
        };
        var empty = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell);

        Assert.False(special.CanDelete);
        Assert.False(multiple.CanDelete);
        Assert.False(empty.CanDelete);

        // ПКМ по особому событию не открывает удаление урока.
        vm.RequestDeleteCell(special);
        Assert.False(vm.IsDeleteConfirmOpen);
    }

    [Fact]
    public void Cell_Replacement_HighlightsOrangeAndShowsReplacementTeacher()
    {
        var vm = NewViewModel();
        var entry = new ScheduleEntryDto
        {
            Id = 10,
            Discipline = "Математика",
            TeacherId = 1,
            Teacher = "Иванов И. И.",
            ReplacementTeacherId = 2,
            ReplacementTeacher = "Петров П. П.",
            IsReplacement = true
        };
        var cell = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            Entry = entry,
            Entries = new[] { entry }
        };
        cell.InitializeEntryLines();

        Assert.Equal("#FFF3E6", cell.Background);
        Assert.Equal("#D98032", cell.BorderBrush);
        var line = Assert.Single(cell.EntryLines);
        Assert.True(line.IsReplacement);
        Assert.Equal("Петров П. П. (замена)", line.Teacher);
        Assert.Equal("#D98032", line.TeacherBrush);
    }

    [Fact]
    public async Task OpenReplacementDialog_ExcludesOriginalTeacher_AndAssignsReplacement()
    {
        var api = Substitute.For<IApiClient>();
        api.SetScheduleReplacementAsync(10, 2).Returns(ApiResult.Ok());

        var vm = NewViewModel(api);
        vm.Disciplines = new System.Collections.ObjectModel.ObservableCollection<DisciplineDto>
        {
            new() { Id = 3, NameDiscipline = "Математика" }
        };
        vm.Teachers = new System.Collections.ObjectModel.ObservableCollection<TeacherDto>
        {
            new() { Id = 1, FullName = "Иванов И. И." },
            new() { Id = 2, FullName = "Петров П. П." }
        };
        vm.Cabinets = new System.Collections.ObjectModel.ObservableCollection<CabinetDto>
        {
            new() { Id = 5, NumCab = "12" }
        };
        vm.Groups = new System.Collections.ObjectModel.ObservableCollection<GroupDto>
        {
            new() { Id = 1, NumberGroup = "102" }
        };
        vm.Lessons = new System.Collections.ObjectModel.ObservableCollection<ScheduleLessonDto>
        {
            new() { Id = 1, Number = 1 }
        };

        var cell = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            GroupId = 1,
            GroupNumber = "102",
            Lesson = new ScheduleLessonDto { Id = 1, Number = 1 },
            Entry = new ScheduleEntryDto
            {
                Id = 10,
                DisciplineId = 3,
                Discipline = "Математика",
                TeacherId = 1,
                Teacher = "Иванов И. И.",
                CabinetId = 5
            }
        };

        vm.EditCell(cell);
        Assert.True(vm.IsEditorOpen);
        Assert.True(vm.CanAssignReplacement);
        Assert.False(vm.HasReplacement);

        vm.OpenReplacementDialogCommand.Execute(null);
        Assert.True(vm.IsReplacementDialogOpen);
        var candidate = Assert.Single(vm.ReplacementCandidates);
        Assert.Equal(2, candidate.Id);

        vm.SelectedReplacementTeacher = candidate;
        await vm.ConfirmReplacementCommand.ExecuteAsync(null);

        await api.Received(1).SetScheduleReplacementAsync(10, 2);
        Assert.Equal("Замена назначена.", vm.StatusMessage);
        Assert.False(vm.IsEditorOpen);
        Assert.False(vm.IsReplacementDialogOpen);
    }

    [Fact]
    public async Task ConfirmReplacement_WhenServerRejects_ShowsErrorAndKeepsDialog()
    {
        var api = Substitute.For<IApiClient>();
        api.SetScheduleReplacementAsync(10, 2)
            .Returns(ApiResult.Fail("Преподаватель уже занят в это время"));

        var vm = NewViewModel(api);
        vm.Teachers = new System.Collections.ObjectModel.ObservableCollection<TeacherDto>
        {
            new() { Id = 1, FullName = "Иванов И. И." },
            new() { Id = 2, FullName = "Петров П. П." }
        };
        vm.Disciplines = new System.Collections.ObjectModel.ObservableCollection<DisciplineDto>
        {
            new() { Id = 3, NameDiscipline = "Математика" }
        };
        vm.Cabinets = new System.Collections.ObjectModel.ObservableCollection<CabinetDto>
        {
            new() { Id = 5, NumCab = "12" }
        };
        vm.Groups = new System.Collections.ObjectModel.ObservableCollection<GroupDto>
        {
            new() { Id = 1, NumberGroup = "102" }
        };
        vm.Lessons = new System.Collections.ObjectModel.ObservableCollection<ScheduleLessonDto>
        {
            new() { Id = 1, Number = 1 }
        };
        var cell = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            GroupId = 1,
            GroupNumber = "102",
            Lesson = new ScheduleLessonDto { Id = 1, Number = 1 },
            Entry = new ScheduleEntryDto
            {
                Id = 10, DisciplineId = 3, Discipline = "Математика",
                TeacherId = 1, Teacher = "Иванов И. И.", CabinetId = 5
            }
        };
        vm.EditCell(cell);
        vm.OpenReplacementDialogCommand.Execute(null);
        vm.SelectedReplacementTeacher = vm.ReplacementCandidates[0];

        await vm.ConfirmReplacementCommand.ExecuteAsync(null);

        Assert.Equal("Преподаватель уже занят в это время", vm.ReplacementError);
        Assert.True(vm.HasReplacementError);
        Assert.Null(vm.ErrorMessage);
        Assert.True(vm.IsReplacementDialogOpen);
        Assert.True(vm.IsEditorOpen);
        Assert.False(vm.IsSaving);
    }

    [Fact]
    public async Task RemoveReplacement_FromLessonPanel_CallsApiAndShowsStatus()
    {
        var api = Substitute.For<IApiClient>();
        api.RemoveScheduleReplacementAsync(10).Returns(ApiResult.Ok());
        var vm = NewViewModel(api);
        vm.Disciplines = new System.Collections.ObjectModel.ObservableCollection<DisciplineDto>
        {
            new() { Id = 3, NameDiscipline = "Математика" }
        };
        vm.Teachers = new System.Collections.ObjectModel.ObservableCollection<TeacherDto>
        {
            new() { Id = 1, FullName = "Иванов И. И." },
            new() { Id = 2, FullName = "Петров П. П." }
        };
        vm.Cabinets = new System.Collections.ObjectModel.ObservableCollection<CabinetDto>
        {
            new() { Id = 5, NumCab = "12" }
        };
        vm.Groups = new System.Collections.ObjectModel.ObservableCollection<GroupDto>
        {
            new() { Id = 1, NumberGroup = "102" }
        };
        vm.Lessons = new System.Collections.ObjectModel.ObservableCollection<ScheduleLessonDto>
        {
            new() { Id = 1, Number = 1 }
        };
        var cell = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            GroupId = 1,
            GroupNumber = "102",
            Lesson = new ScheduleLessonDto { Id = 1, Number = 1 },
            Entry = new ScheduleEntryDto
            {
                Id = 10, DisciplineId = 3, Discipline = "Математика",
                TeacherId = 1, Teacher = "Иванов И. И.", CabinetId = 5,
                ReplacementTeacherId = 2, ReplacementTeacher = "Петров П. П.", IsReplacement = true
            }
        };
        vm.EditCell(cell);

        Assert.True(vm.HasReplacement);
        Assert.True(vm.CanAssignReplacement);
        await vm.RemoveReplacementCommand.ExecuteAsync(null);

        await api.Received(1).RemoveScheduleReplacementAsync(10);
        Assert.Equal("Замена снята.", vm.StatusMessage);
        Assert.False(vm.IsEditorOpen);
    }

    [Fact]
    public async Task ConfirmExam_WithAssistants_SendsDisciplineTeacherAndAssistantIds()
    {
        var api = Substitute.For<IApiClient>();
        SetupEditorDay(api);
        api.PlaceScheduleSpecialAsync(Arg.Any<ScheduleSpecialRequest>())
            .Returns(ScheduleSpecialResult.Ok(new ScheduleSpecialPlacementDto
            {
                PlacedCount = 7, SkippedCount = 0, TotalCount = 7
            }));

        var vm = NewViewModel(api);
        await WaitUntilAsync(() => vm.GroupColumns.Count == 1);
        vm.GroupColumns[0].PlaceExamCommand!.Execute(null);

        Assert.True(vm.IsExamDialogOpen, vm.ErrorMessage);
        Assert.Empty(vm.ExamAssistantOptions);

        // Меняем преподавателя экзамена: старый становится доступным ассистентом.
        vm.ExamTeachers.Add(new TeacherDto { Id = 5, FullName = "Петров П. П." });
        vm.SelectedExamTeacher = vm.ExamTeachers.Last();
        var assistant = Assert.Single(vm.ExamAssistantOptions);
        Assert.Equal(4, assistant.Teacher.Id);

        // Без отмеченного ассистента подтверждение отклоняется.
        vm.HasExamAssistants = true;
        await vm.ConfirmExamCommand.ExecuteAsync(null);
        Assert.True(vm.IsExamDialogOpen);
        Assert.Contains("ассистента", vm.ExamError);
        Assert.Null(vm.ErrorMessage);
        await api.DidNotReceive().PlaceScheduleSpecialAsync(Arg.Any<ScheduleSpecialRequest>());

        assistant.IsSelected = true;
        await vm.ConfirmExamCommand.ExecuteAsync(null);
        await WaitUntilAsync(() => !vm.IsExamDialogOpen);

        await api.Received(1).PlaceScheduleSpecialAsync(Arg.Is<ScheduleSpecialRequest>(request =>
            request.Kind == "Exam" &&
            request.DisciplineId == 2 &&
            request.TeacherId == 5 &&
            request.AssistantIds != null &&
            request.AssistantIds.Count == 1 &&
            request.AssistantIds[0] == 4));
    }

    [Fact]
    public async Task ConfirmExam_WithoutDisciplineOrTeacher_ShowsValidationError()
    {
        var api = Substitute.For<IApiClient>();
        SetupEditorDay(api);
        var vm = NewViewModel(api);
        await WaitUntilAsync(() => vm.GroupColumns.Count == 1);
        vm.GroupColumns[0].PlaceExamCommand!.Execute(null);

        vm.SelectedExamDiscipline = null;
        await vm.ConfirmExamCommand.ExecuteAsync(null);
        Assert.True(vm.IsExamDialogOpen);
        Assert.Equal("Для экзамена выберите дисциплину.", vm.ExamError);
        Assert.Null(vm.ErrorMessage);
        Assert.Null(vm.ErrorMessage);

        vm.SelectedExamDiscipline = vm.ExamDisciplines[0];
        vm.SelectedExamTeacher = null;
        await vm.ConfirmExamCommand.ExecuteAsync(null);
        Assert.True(vm.IsExamDialogOpen);
        Assert.Equal("Для экзамена выберите преподавателя.", vm.ExamError);
        await api.DidNotReceive().PlaceScheduleSpecialAsync(Arg.Any<ScheduleSpecialRequest>());
    }

    // --- M18+: редактирование и удаление практик/экзаменов, ошибки в модалках ---

    [Fact]
    public void Cell_SpecialEntry_SupportsContextMenuDeleteWithOwnLabel()
    {
        var vm = NewViewModel();
        var practiceEntry = new ScheduleEntryDto
        {
            Id = 77,
            GroupId = 7,
            IsSpecial = true,
            SpecialKind = "Practice",
            PracticeType = "PP",
            PracticeTypeName = "ПП",
            SpecialLabel = "Практика · ПП",
            Letter = "Р",
            LessonNumber = 2,
            LessonId = 12,
            Date = "2026-12-19"
        };
        var practiceCell = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            GroupId = 7,
            GroupNumber = "101",
            Lesson = new ScheduleLessonDto { Id = 12, Number = 2 },
            Entry = practiceEntry,
            Entries = new[] { practiceEntry }
        };

        Assert.True(practiceCell.IsSpecialEntry);
        Assert.False(practiceCell.CanDelete);
        Assert.True(practiceCell.CanDeleteSpecial);
        Assert.False(practiceCell.CanEditLesson);
        Assert.Equal("Удалить практику", practiceCell.DeleteSpecialLabel);
        Assert.True(practiceCell.DeleteCommand.CanExecute(null));

        var examEntry = new ScheduleEntryDto
        {
            Id = 88,
            GroupId = 7,
            IsSpecial = true,
            SpecialKind = "Exam",
            Discipline = "Математика",
            SpecialLabel = "Математика",
            Letter = "Э",
            LessonNumber = 1,
            LessonId = 11,
            Date = "2026-12-19"
        };
        var examCell = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            GroupId = 7,
            GroupNumber = "101",
            Lesson = new ScheduleLessonDto { Id = 11, Number = 1 },
            Entry = examEntry,
            Entries = new[] { examEntry }
        };

        Assert.True(examCell.CanDeleteSpecial);
        Assert.False(examCell.CanDelete);
        Assert.Equal("Удалить экзамен", examCell.DeleteSpecialLabel);

        var regularEntry = new ScheduleEntryDto
        {
            Id = 10,
            Discipline = "Математика",
            TeacherId = 4,
            LessonId = 11,
            LessonNumber = 1
        };
        var regularCell = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            GroupId = 7,
            GroupNumber = "101",
            Lesson = new ScheduleLessonDto { Id = 11, Number = 1 },
            Entry = regularEntry,
            Entries = new[] { regularEntry }
        };

        Assert.False(regularCell.IsSpecialEntry);
        Assert.True(regularCell.CanDelete);
        Assert.False(regularCell.CanDeleteSpecial);
        Assert.True(regularCell.CanEditLesson);
        Assert.True(regularCell.DeleteCommand.CanExecute(null));

        var multipleCell = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            GroupId = 7,
            GroupNumber = "101",
            Lesson = new ScheduleLessonDto { Id = 11, Number = 1 },
            Entry = regularEntry,
            Entries = new[]
            {
                regularEntry,
                new ScheduleEntryDto { Id = 11, IsSpecial = true, SpecialKind = "Practice", Date = "2026-12-19" }
            }
        };

        Assert.False(multipleCell.CanDeleteSpecial);
        Assert.False(multipleCell.CanDelete);
        Assert.False(multipleCell.DeleteCommand.CanExecute(null));
    }

    [Fact]
    public async Task DeleteSpecial_FromCellCommand_CallsApiWithEntryIdAndClosesConfirm()
    {
        var api = Substitute.For<IApiClient>();
        api.RemoveScheduleSpecialAsync(
                Arg.Any<DateOnly>(), Arg.Any<int>(), Arg.Any<string>(),
                Arg.Any<string?>(), Arg.Any<int?>())
            .Returns(Task.FromResult(ApiResult.Ok()));
        var vm = NewViewModel(api);

        var entry = new ScheduleEntryDto
        {
            Id = 77,
            GroupId = 7,
            IsSpecial = true,
            SpecialKind = "Practice",
            PracticeType = "PP",
            PracticeTypeName = "ПП",
            SpecialLabel = "Практика · ПП",
            Letter = "Р",
            LessonNumber = 2,
            LessonId = 12,
            Date = "2026-12-19"
        };
        var cell = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            GroupId = 7,
            GroupNumber = "101",
            Lesson = new ScheduleLessonDto { Id = 12, Number = 2 },
            Entry = entry,
            Entries = new[] { entry }
        };

        cell.DeleteCommand.Execute(null);

        Assert.True(vm.IsDeleteConfirmOpen);
        Assert.Equal("Удалить практику?", vm.DeleteConfirmTitle);
        Assert.Contains("практику ПП", vm.DeleteSummary);
        Assert.False(vm.HasDeleteError);

        await vm.ConfirmDeleteLessonCommand.ExecuteAsync(null);

        Assert.False(vm.IsDeleteConfirmOpen);
        Assert.False(vm.IsDeleteConfirmOpen);
        Assert.Equal("Практика удалена из расписания.", vm.StatusMessage);
        await api.Received(1).RemoveScheduleSpecialAsync(
            new DateOnly(2026, 12, 19), 7, "Practice", "PP", 77);
    }

    [Fact]
    public async Task DeleteSpecial_FromEditDialog_ShowsErrorAndKeepsConfirmOpen()
    {
        var api = Substitute.For<IApiClient>();
        SetupEditorDay(api);
        var results = new Queue<ApiResult>(new[]
        {
            ApiResult.Fail("Не удалось удалить событие."),
            ApiResult.Ok()
        });
        api.RemoveScheduleSpecialAsync(
                Arg.Any<DateOnly>(), Arg.Any<int>(), Arg.Any<string>(),
                Arg.Any<string?>(), Arg.Any<int?>())
            .Returns(_ => Task.FromResult(results.Dequeue()));

        var vm = NewViewModel(api);
        await WaitUntilAsync(() => vm.GroupColumns.Count == 1);
        var cell = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            GroupId = 7,
            GroupNumber = "101",
            Lesson = new ScheduleLessonDto { Id = 11, Number = 1 }
        };

        vm.EditEntry(cell, new ScheduleEntryDto
        {
            Id = 88,
            GroupId = 7,
            LessonId = 11,
            LessonNumber = 1,
            Date = "2026-12-19",
            IsSpecial = true,
            SpecialKind = "Exam",
            DisciplineId = 2,
            Discipline = "Математика",
            SpecialLabel = "Математика",
            TeacherId = 4,
            Teacher = "Иванова Е. А.",
            CabinetId = 5,
            Cabinet = "101",
            Letter = "Э"
        });

        Assert.True(vm.IsExamDialogOpen);
        Assert.True(vm.IsEditingSpecial);

        vm.RequestDeleteEditingSpecialCommand.Execute(null);
        Assert.True(vm.IsDeleteConfirmOpen);
        Assert.Equal("Удалить экзамен?", vm.DeleteConfirmTitle);
        Assert.Contains("экзамен «Математика»", vm.DeleteSummary);

        await vm.ConfirmDeleteLessonCommand.ExecuteAsync(null);

        Assert.True(vm.IsDeleteConfirmOpen);
        Assert.True(vm.HasDeleteError);
        Assert.Equal("Не удалось удалить событие.", vm.DeleteError);
        Assert.Null(vm.ErrorMessage);
        Assert.True(vm.IsExamDialogOpen);
        Assert.False(vm.ShowPanelError);
        Assert.False(vm.IsSaving);
        await api.Received(1).RemoveScheduleSpecialAsync(
            new DateOnly(2026, 12, 19), 7, "Exam", null, 88);

        await vm.ConfirmDeleteLessonCommand.ExecuteAsync(null);

        Assert.False(vm.IsDeleteConfirmOpen);
        Assert.False(vm.IsExamDialogOpen);
        Assert.False(vm.IsEditingSpecial);
        Assert.False(vm.HasDeleteError);
        Assert.Equal("Экзамен удалён из расписания.", vm.StatusMessage);
        await api.Received(2).RemoveScheduleSpecialAsync(
            new DateOnly(2026, 12, 19), 7, "Exam", null, 88);
    }

    [Fact]
    public async Task EditPracticeDialog_ShowsServerErrorAndRetriesWithEntryId()
    {
        var api = Substitute.For<IApiClient>();
        SetupEditorDay(api);
        var results = new Queue<ScheduleSpecialResult>(new[]
        {
            ScheduleSpecialResult.Fail("Практика ПП: нет свободных уроков."),
            ScheduleSpecialResult.Ok(new ScheduleSpecialPlacementDto
            {
                PlacedCount = 8,
                SkippedCount = 0,
                TotalCount = 8,
                Message = "Практика ПП: обновлено 8 уроков"
            })
        });
        api.PlaceScheduleSpecialAsync(Arg.Any<ScheduleSpecialRequest>())
            .Returns(_ => Task.FromResult(results.Dequeue()));

        var vm = NewViewModel(api);
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 10));
        await WaitUntilAsync(() => vm.GroupColumns.Count == 1);
        var cell = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            GroupId = 7,
            GroupNumber = "101",
            Lesson = new ScheduleLessonDto { Id = 11, Number = 1 }
        };

        vm.EditEntry(cell, new ScheduleEntryDto
        {
            Id = 55,
            GroupId = 7,
            LessonId = 11,
            LessonNumber = 1,
            Date = "2026-12-19",
            IsSpecial = true,
            SpecialKind = "Practice",
            PracticeType = "UP",
            PracticeTypeName = "УП",
            SpecialLabel = "Практика · УП",
            Letter = "А"
        });

        Assert.False(vm.IsEditorOpen);
        Assert.True(vm.IsPracticeDialogOpen);
        Assert.True(vm.IsEditingSpecial);
        Assert.Equal("Редактировать практику", vm.PracticeDialogTitle);
        Assert.Equal("Сохранить", vm.PracticeDialogSubmitLabel);
        Assert.Equal(new[] { "UP", "PP", "PPD" },
            vm.PracticeTypeOptions.Select(o => o.PracticeType));
        Assert.Equal("UP", vm.SelectedPracticeType?.PracticeType);
        Assert.Contains("ПРАКТИКА", vm.PracticeDialogSummary);

        vm.SelectedPracticeType = vm.PracticeTypeOptions.Single(o => o.PracticeType == "PP");
        await vm.ConfirmPracticeCommand.ExecuteAsync(null);

        Assert.True(vm.IsPracticeDialogOpen);
        Assert.True(vm.HasPracticeError);
        Assert.Equal("Практика ПП: нет свободных уроков.", vm.PracticeError);
        Assert.Null(vm.ErrorMessage);
        Assert.False(vm.HasError);
        Assert.False(vm.ShowPanelError);
        Assert.False(vm.IsSaving);

        await vm.ConfirmPracticeCommand.ExecuteAsync(null);

        Assert.False(vm.IsPracticeDialogOpen);
        Assert.False(vm.IsEditingSpecial);
        Assert.False(vm.HasPracticeError);
        Assert.Equal("Практика ПП: обновлено 8 уроков.", vm.StatusMessage);
        await api.Received(2).PlaceScheduleSpecialAsync(Arg.Is<ScheduleSpecialRequest>(request =>
            request.EntryId == 55 &&
            request.GroupId == 7 &&
            request.Kind == "Practice" &&
            request.PracticeType == "PP" &&
            request.SemesterNumber == 3 &&
            request.Date == new DateOnly(2026, 12, 10)));
    }

    [Fact]
    public async Task EditExamDialog_ShowsServerErrorAndRetriesWithEntryId()
    {
        var api = Substitute.For<IApiClient>();
        var allTeachers = new List<TeacherDto>
        {
            new() { Id = 4, FullName = "Иванова Е. А." },
            new() { Id = 5, FullName = "Петров П. П." }
        };
        SetupEditorDay(api, allTeachers: allTeachers);
        var results = new Queue<ScheduleSpecialResult>(new[]
        {
            ScheduleSpecialResult.Fail("Экзамен «Математика»: нет свободных уроков."),
            ScheduleSpecialResult.Ok(new ScheduleSpecialPlacementDto
            {
                PlacedCount = 7,
                SkippedCount = 0,
                TotalCount = 7,
                Message = "Экзамен «Математика»: обновлено 7 уроков"
            })
        });
        api.PlaceScheduleSpecialAsync(Arg.Any<ScheduleSpecialRequest>())
            .Returns(_ => Task.FromResult(results.Dequeue()));

        var vm = NewViewModel(api);
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 10));
        await WaitUntilAsync(() => vm.GroupColumns.Count == 1 && vm.Teachers.Count == 2);
        var cell = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            GroupId = 7,
            GroupNumber = "101",
            Lesson = new ScheduleLessonDto { Id = 11, Number = 1 }
        };

        vm.EditEntry(cell, new ScheduleEntryDto
        {
            Id = 66,
            GroupId = 7,
            LessonId = 11,
            LessonNumber = 1,
            Date = "2026-12-19",
            IsSpecial = true,
            SpecialKind = "Exam",
            DisciplineId = 2,
            Discipline = "Математика",
            SpecialLabel = "Математика",
            TeacherId = 4,
            Teacher = "Иванова Е. А.",
            CabinetId = 5,
            Cabinet = "101",
            Letter = "Э"
        });

        Assert.True(vm.IsExamDialogOpen);
        Assert.True(vm.IsEditingSpecial);
        Assert.Equal("Редактировать экзамен", vm.ExamDialogTitle);
        Assert.Equal("Сохранить", vm.ExamDialogSubmitLabel);
        Assert.Equal(2, vm.ExamTeachers.Count);
        Assert.Equal(2, vm.SelectedExamDiscipline?.Id);
        Assert.Equal(4, vm.SelectedExamTeacher?.Id);
        Assert.Equal(5, vm.SelectedExamCabinet?.Id);

        vm.SelectedExamTeacher = vm.ExamTeachers.Single(t => t.Id == 5);
        await vm.ConfirmExamCommand.ExecuteAsync(null);

        Assert.True(vm.IsExamDialogOpen);
        Assert.True(vm.HasExamError);
        Assert.Equal("Экзамен «Математика»: нет свободных уроков.", vm.ExamError);
        Assert.Null(vm.ErrorMessage);
        Assert.False(vm.ShowPanelError);
        Assert.False(vm.IsSaving);
        await api.Received(1).PlaceScheduleSpecialAsync(Arg.Is<ScheduleSpecialRequest>(request =>
            request.EntryId == 66 &&
            request.GroupId == 7 &&
            request.Kind == "Exam" &&
            request.CabinetId == 5 &&
            request.DisciplineId == 2 &&
            request.TeacherId == 5 &&
            request.SemesterNumber == 3));

        await vm.ConfirmExamCommand.ExecuteAsync(null);

        Assert.False(vm.IsExamDialogOpen);
        Assert.False(vm.IsEditingSpecial);
        Assert.False(vm.HasExamError);
        Assert.Equal("Экзамен «Математика»: обновлено 7 уроков.", vm.StatusMessage);
    }

    [Fact]
    public async Task OpenReplacementDialog_IncludesAllFreeTeachersFromFullList()
    {
        var api = Substitute.For<IApiClient>();
        var allTeachers = new List<TeacherDto>
        {
            new() { Id = 4, FullName = "Иванова Е. А." },
            new() { Id = 5, FullName = "Петров П. П." },
            new() { Id = 6, FullName = "Сидоров С. С." },
            new() { Id = 7, FullName = "Кузнецов К. К." }
        };
        SetupEditorDay(api, allTeachers: allTeachers);
        var lesson = new ScheduleLessonDto
        {
            Id = 11, Number = 1, TimeStart = "09:00", TimeEnd = "09:45"
        };
        var day = new CorpusScheduleDto
        {
            CorpusId = 3,
            Date = ScheduleTestDataDate,
            DayOfWeek = 3,
            Lessons = new List<ScheduleLessonDto> { lesson },
            Groups = new List<CorpusScheduleGroupDto>
            {
                new()
                {
                    GroupId = 7,
                    NumberGroup = "101",
                    CourseName = "2 курс",
                    Entries = new List<ScheduleEntryDto>
                    {
                        new()
                        {
                            Id = 20,
                            Date = ScheduleTestDataDate,
                            LessonId = 11,
                            LessonNumber = 1,
                            TeacherId = 6,
                            Teacher = "Сидоров С. С."
                        },
                        new()
                        {
                            Id = 21,
                            Date = ScheduleTestDataDate,
                            LessonId = 12,
                            LessonNumber = 2,
                            IsSpecial = true,
                            SpecialKind = "Exam",
                            TeacherId = 7,
                            Teacher = "Кузнецов К. К.",
                            Letter = "Э"
                        }
                    }
                }
            }
        };
        api.GetCorpusScheduleAsync(3, Arg.Any<DateTime>(), Arg.Any<int?>())
            .Returns(Task.FromResult<CorpusScheduleDto?>(day));

        var vm = NewViewModel(api);
        await WaitUntilAsync(() => vm.GroupColumns.Count == 1 && vm.Teachers.Count == 4);
        var cell = new ScheduleEditorCellViewModel(
            vm.EditCell, vm.EditEntry, vm.CopyCell, vm.PasteCell, vm.ContinueCell, vm.RequestDeleteCell)
        {
            GroupId = 7,
            GroupNumber = "101",
            Lesson = lesson,
            Entry = new ScheduleEntryDto
            {
                Id = 10,
                Date = ScheduleTestDataDate,
                GroupId = 7,
                LessonId = 11,
                LessonNumber = 1,
                DisciplineId = 2,
                Discipline = "Математика",
                TeacherId = 4,
                Teacher = "Иванова Е. А.",
                CabinetId = 5,
                Cabinet = "101"
            }
        };

        vm.EditCell(cell);
        Assert.True(vm.IsEditorOpen);
        vm.OpenReplacementDialogCommand.Execute(null);

        Assert.True(vm.IsReplacementDialogOpen);
        var candidate = Assert.Single(vm.ReplacementCandidates);
        Assert.Equal(5, candidate.Id);
        Assert.Equal(5, vm.SelectedReplacementTeacher?.Id);
        Assert.False(vm.HasReplacementError);
    }

    [Fact]
    public async Task GroupView_ExposesCurriculumFlags_AndBlocksUnavailableSpecial()
    {
        var api = Substitute.For<IApiClient>();
        var plan = new ScheduleCurriculumDto
        {
            HasPlan = true,
            SemesterNumber = 3,
            Practices = new List<ScheduleCurriculumPracticeDto>
            {
                new() { PracticeType = "UP", PracticeTypeName = "УП", Hours = 1 }
            }
        };
        SetupEditorDay(api, curriculum: plan);
        var vm = NewViewModel(api);
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 10));
        await WaitUntilAsync(() => vm.GroupColumns.Count == 1);
        var group = vm.GroupColumns.Single();

        Assert.True(group.HasPlan);
        Assert.True(group.HasUpPractice);
        Assert.False(group.HasPpPractice);
        Assert.False(group.HasPpdPractice);
        Assert.True(group.HasPractices);
        Assert.False(group.HasExams);
        Assert.False(group.CanRemovePractice);
        Assert.False(group.CanRemoveExam);

        group.PlacePracticeCommand!.Execute("PP");

        Assert.True(vm.HasError);
        Assert.Contains("нет практики ПП в семестре 3", vm.ErrorMessage);
        await api.DidNotReceive().PlaceScheduleSpecialAsync(Arg.Any<ScheduleSpecialRequest>());

        group.PlaceExamCommand!.Execute(null);

        Assert.False(vm.IsExamDialogOpen);
        Assert.True(vm.HasError);
        Assert.Contains("нет экзаменов в семестре 3", vm.ErrorMessage);
    }

    [Fact]
    public async Task GroupView_WithPlanSpecials_EnablesRemovalCommands()
    {
        var api = Substitute.For<IApiClient>();
        var plan = new ScheduleCurriculumDto
        {
            HasPlan = true,
            SemesterNumber = 3,
            Practices = new List<ScheduleCurriculumPracticeDto>
            {
                new() { PracticeType = "UP", PracticeTypeName = "УП", Hours = 1 },
                new() { PracticeType = "PP", PracticeTypeName = "ПП", Hours = 1 },
                new() { PracticeType = "PPD", PracticeTypeName = "ППД", Hours = 1 }
            },
            Exams = new List<ScheduleCurriculumExamDto>
            {
                new() { DisciplineId = 2, DisciplineName = "Математика", Hours = 2 }
            }
        };
        var lesson = new ScheduleLessonDto { Id = 11, Number = 1 };
        var day = new CorpusScheduleDto
        {
            CorpusId = 3,
            Date = ScheduleTestDataDate,
            DayOfWeek = 3,
            Lessons = new List<ScheduleLessonDto> { lesson },
            Groups = new List<CorpusScheduleGroupDto>
            {
                new()
                {
                    GroupId = 7,
                    NumberGroup = "101",
                    CourseName = "2 курс",
                    Entries = new List<ScheduleEntryDto>
                    {
                        new()
                        {
                            Id = 30, Date = ScheduleTestDataDate, LessonId = 11, LessonNumber = 1,
                            IsSpecial = true, SpecialKind = "Practice", PracticeType = "UP",
                            Letter = "А"
                        },
                        new()
                        {
                            Id = 31, Date = ScheduleTestDataDate, LessonId = 12, LessonNumber = 2,
                            IsSpecial = true, SpecialKind = "Exam", Letter = "Э"
                        }
                    }
                }
            }
        };
        SetupEditorDay(api, curriculum: plan);
        api.GetCorpusScheduleAsync(3, Arg.Any<DateTime>(), Arg.Any<int?>())
            .Returns(Task.FromResult<CorpusScheduleDto?>(day));

        var vm = NewViewModel(api);
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 10));
        await WaitUntilAsync(() => vm.GroupColumns.Count == 1);
        var group = vm.GroupColumns.Single();

        Assert.True(group.HasPlan);
        Assert.True(group.HasUpPractice);
        Assert.True(group.HasPpPractice);
        Assert.True(group.HasPpdPractice);
        Assert.True(group.HasPractices);
        Assert.True(group.HasExams);
        Assert.True(group.CanRemovePractice);
        Assert.True(group.CanRemoveExam);
    }

    private static void SetupEditorDay(
        IApiClient api,
        List<TeacherDto>? allTeachers = null,
        ScheduleCurriculumDto? curriculum = null)
    {
        var corpus = new CorpusDto { Id = 3, NameCorpus = "Корпус" };
        var group = new GroupDto
        {
            Id = 7,
            NumberGroup = "101",
            CourseName = "2 курс",
            CourseId = 2,
            CorpusId = 3
        };
        var lesson = new ScheduleLessonDto { Id = 11, Number = 1, TimeStart = "09:00", TimeEnd = "09:45" };
        var cabinet = new CabinetDto { Id = 5, NumCab = "101", CorpusId = 3 };

        api.GetCorpusesAsync().Returns(new List<CorpusDto> { corpus });
        api.GetDisciplinesAsync().Returns(new List<DisciplineDto>
        {
            new() { Id = 2, NameDiscipline = "Математика" }
        });
        api.GetTeachersAsync().Returns(allTeachers ?? new List<TeacherDto>
        {
            new() { Id = 4, FullName = "Иванова Е. А." }
        });
        api.GetGroupsAsync(3).Returns(new List<GroupDto> { group });
        api.GetLessonsAsync(3).Returns(new List<ScheduleLessonDto> { lesson });
        api.GetLookupCabinetsAsync(3).Returns(new List<CabinetDto> { cabinet });
        api.GetSubgroupsAsync(7).Returns(new List<SubgroupDto>());
        api.GetScheduleCurriculumAsync(7, Arg.Any<int>()).Returns(
            Task.FromResult<ScheduleCurriculumDto?>(curriculum ?? new ScheduleCurriculumDto
            {
                HasPlan = true,
                SemesterNumber = 3,
                Disciplines = new List<ScheduleCurriculumDisciplineDto>
                {
                    new()
                    {
                        DisciplineId = 2,
                        DisciplineName = "Математика",
                        Planned = 10,
                        Remaining = 10
                    }
                },
                Practices = new List<ScheduleCurriculumPracticeDto>
                {
                    new() { PracticeType = "UP", PracticeTypeName = "УП", Hours = 1 },
                    new() { PracticeType = "PP", PracticeTypeName = "ПП", Hours = 1 },
                    new() { PracticeType = "PPD", PracticeTypeName = "ППД", Hours = 1 }
                },
                Exams = new List<ScheduleCurriculumExamDto>
                {
                    new()
                    {
                        DisciplineId = 2,
                        DisciplineName = "Математика",
                        Code = "ОУД.01",
                        Hours = 2
                    }
                }
            }));
        api.GetCorpusScheduleAsync(3, Arg.Any<DateTime>(), Arg.Any<int?>())
            .Returns(Task.FromResult<CorpusScheduleDto?>(new CorpusScheduleDto
            {
                CorpusId = 3,
                Date = ScheduleTestDataDate,
                DayOfWeek = 3,
                Lessons = new List<ScheduleLessonDto> { lesson },
                Groups = new List<CorpusScheduleGroupDto>
                {
                    new()
                    {
                        GroupId = 7,
                        NumberGroup = "101",
                        CourseName = "2 курс",
                        Entries = new List<ScheduleEntryDto>()
                    }
                }
            }));
    }

    private const string ScheduleTestDataDate = "2026-12-19";

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                Assert.Fail("Условие не выполнилось за отведённое время.");
            await Task.Delay(10);
        }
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
