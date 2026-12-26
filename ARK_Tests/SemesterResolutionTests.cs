using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using ark_app.Models;
using ark_app.Services;
using ark_app.ViewModels;
using NSubstitute;

namespace ARK_Tests;

/// <summary>
/// Семестр группы определяется курсом и выбранной датой:
/// сентябрь–декабрь — нечётный семестр курса, январь–август — чётный.
/// Всего 8 семестров.
/// </summary>
public class SemesterResolutionTests
{
    [Theory]
    [InlineData(1, 9, 1)]
    [InlineData(1, 12, 1)]
    [InlineData(1, 1, 2)]
    [InlineData(1, 2, 2)]
    [InlineData(1, 8, 2)]
    [InlineData(2, 9, 3)]
    [InlineData(2, 12, 3)]
    [InlineData(2, 1, 4)]
    [InlineData(2, 2, 4)]
    [InlineData(3, 9, 5)]
    [InlineData(3, 1, 6)]
    [InlineData(4, 9, 7)]
    [InlineData(4, 1, 8)]
    public void ResolveSemesterForCourse_SwitchesAfterNewYear(
        int course, int month, int expected)
    {
        Assert.Equal(expected,
            ScheduleEditorViewModel.ResolveSemesterForCourse(course, new DateTime(2026, month, 15)));
    }

    [Theory]
    [InlineData(5, 9, 8)]
    [InlineData(6, 2, 8)]
    [InlineData(0, 9, 1)]
    [InlineData(0, 2, 2)]
    public void ResolveSemesterForCourse_ClampsToEightSemesters(
        int course, int month, int expected)
    {
        Assert.Equal(expected,
            ScheduleEditorViewModel.ResolveSemesterForCourse(course, new DateTime(2026, month, 15)));
    }

    [Theory]
    [InlineData("1 курс", 0, 9, 1)]
    [InlineData("1 курс", 0, 2, 2)]
    [InlineData("2 курс", 0, 9, 3)]
    [InlineData("2 курс", 0, 2, 4)]
    [InlineData("3 курс", 0, 9, 5)]
    [InlineData("3 курс", 0, 2, 6)]
    [InlineData("4 курс", 0, 9, 7)]
    [InlineData("4 курс", 0, 2, 8)]
    [InlineData("", 2, 9, 3)]
    [InlineData("", 2, 2, 4)]
    public void ResolveSemester_UsesGroupCourseAndDate(
        string courseName, int courseId, int month, int expected)
    {
        var group = new GroupDto { CourseId = courseId, CourseName = courseName };

        Assert.Equal(expected,
            ScheduleEditorViewModel.ResolveSemester(group, new DateTime(2026, month, 15)));
    }

    [Fact]
    public void ResolveSemester_WithoutDate_UsesToday()
    {
        var group = new GroupDto { CourseId = 2, CourseName = "2 курс" };
        var expected = ScheduleEditorViewModel.ResolveSemesterForCourse(2, DateTime.Today);

        Assert.Equal(expected, ScheduleEditorViewModel.ResolveSemester(group));
    }

    [Fact]
    public void ResolveSemester_NullGroup_ReturnsFirstSemester()
    {
        Assert.Equal(1, ScheduleEditorViewModel.ResolveSemester(null, new DateTime(2027, 1, 15)));
    }

    [Fact]
    public async Task SelectedDate_Change_RecalculatesSemesterAndExamAvailability()
    {
        var api = Substitute.For<IApiClient>();
        var requestedSemesters = new ConcurrentBag<int>();
        SetupFirstCourseDay(api, requestedSemesters);

        var vm = new ScheduleEditorViewModel(api);
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 10));
        await WaitUntilAsync(() => vm.GroupColumns.Count == 1);

        // До Нового года у 1 курса 1 семестр — экзаменов в плане нет.
        Assert.False(vm.GroupColumns[0].HasExams);
        Assert.Contains(1, requestedSemesters);
        Assert.DoesNotContain(2, requestedSemesters);

        // После Нового года — 2 семестр, где «Русский язык» становится экзаменом.
        vm.SelectedDate = new DateTimeOffset(new DateTime(2027, 1, 15));
        await WaitUntilAsync(() =>
            requestedSemesters.Contains(2) &&
            vm.GroupColumns.Count == 1 &&
            vm.GroupColumns[0].HasExams);

        Assert.True(vm.GroupColumns[0].HasExams);

        vm.GroupColumns[0].PlaceExamCommand!.Execute(null);

        Assert.True(vm.IsExamDialogOpen, vm.ErrorMessage);
        var discipline = Assert.Single(vm.ExamDisciplines);
        Assert.Equal("Русский язык", discipline.NameDiscipline);
    }

    [Fact]
    public async Task Save_NewLesson_DependsOnSelectedDateSemester()
    {
        var api = Substitute.For<IApiClient>();
        var vm = new ScheduleEditorViewModel(api);
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 10));
        FillRequiredFields(vm);
        vm.IsEditorOpen = true;
        api.CreateScheduleEntryAsync(Arg.Any<ScheduleEntryRequest>())
            .Returns(ScheduleSaveResult.Ok());

        await vm.SaveCommand.ExecuteAsync(null);

        await api.Received(1).CreateScheduleEntryAsync(
            Arg.Is<ScheduleEntryRequest>(request =>
                request.GroupId == 1 && request.SemesterNumber == 1));

        // Та же группа после Нового года попадает во 2 семестр.
        var api2 = Substitute.For<IApiClient>();
        var vm2 = new ScheduleEditorViewModel(api2);
        vm2.SelectedDate = new DateTimeOffset(new DateTime(2027, 1, 15));
        FillRequiredFields(vm2);
        vm2.IsEditorOpen = true;
        api2.CreateScheduleEntryAsync(Arg.Any<ScheduleEntryRequest>())
            .Returns(ScheduleSaveResult.Ok());

        await vm2.SaveCommand.ExecuteAsync(null);

        await api2.Received(1).CreateScheduleEntryAsync(
            Arg.Is<ScheduleEntryRequest>(request =>
                request.GroupId == 1 && request.SemesterNumber == 2));
    }

    [Fact]
    public async Task Save_SecondCourse_AfterNewYear_UsesFourthSemester()
    {
        var api = Substitute.For<IApiClient>();
        var vm = new ScheduleEditorViewModel(api);
        vm.SelectedDate = new DateTimeOffset(new DateTime(2027, 2, 10));
        FillRequiredFields(vm);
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

        await api.Received(1).CreateScheduleEntryAsync(
            Arg.Is<ScheduleEntryRequest>(request =>
                request.GroupId == 8 && request.SemesterNumber == 4));
    }

    [Fact]
    public async Task SelectedDate_Null_UsesTodaySemester()
    {
        var group = new GroupDto { Id = 8, NumberGroup = "202", CourseId = 2, CourseName = "2 курс" };
        var expected = ScheduleEditorViewModel.ResolveSemester(group, DateTime.Today);

        var api = Substitute.For<IApiClient>();
        var vm = new ScheduleEditorViewModel(api);
        vm.SelectedDate = null;
        vm.GeneratorGroup = group;

        Assert.Equal(expected, vm.GeneratorSemester);
        await Task.CompletedTask;
    }

    private static void SetupFirstCourseDay(
        IApiClient api, ConcurrentBag<int> requestedSemesters)
    {
        var corpus = new CorpusDto { Id = 3, NameCorpus = "Корпус" };
        var group = new GroupDto
        {
            Id = 1,
            NumberGroup = "102",
            CourseId = 1,
            CourseName = "1 курс",
            CorpusId = 3
        };
        var lesson = new ScheduleLessonDto
        {
            Id = 11, Number = 1, TimeStart = "09:00", TimeEnd = "09:45"
        };
        var cabinet = new CabinetDto { Id = 5, NumCab = "101", CorpusId = 3 };

        api.GetCorpusesAsync().Returns(new List<CorpusDto> { corpus });
        api.GetDisciplinesAsync().Returns(new List<DisciplineDto>
        {
            new() { Id = 2, NameDiscipline = "Математика" },
            new() { Id = 3, NameDiscipline = "Русский язык" }
        });
        api.GetTeachersAsync().Returns(new List<TeacherDto>
        {
            new() { Id = 4, FullName = "Иванова Е. А." }
        });
        api.GetGroupsAsync(3).Returns(new List<GroupDto> { group });
        api.GetLessonsAsync(3).Returns(new List<ScheduleLessonDto> { lesson });
        api.GetLookupCabinetsAsync(3).Returns(new List<CabinetDto> { cabinet });
        api.GetSubgroupsAsync(1).Returns(new List<SubgroupDto>());

        api.GetScheduleCurriculumAsync(1, Arg.Any<int>()).Returns(call =>
        {
            var semester = call.ArgAt<int>(1);
            requestedSemesters.Add(semester);
            var plan = new ScheduleCurriculumDto
            {
                HasPlan = true,
                SemesterNumber = semester,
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
                Practices = new List<ScheduleCurriculumPracticeDto>(),
                Exams = new List<ScheduleCurriculumExamDto>()
            };
            if (semester == 2)
            {
                plan.Exams.Add(new ScheduleCurriculumExamDto
                {
                    DisciplineId = 3,
                    DisciplineName = "Русский язык",
                    Code = "ОУД.02",
                    Hours = 2
                });
            }

            return Task.FromResult<ScheduleCurriculumDto?>(plan);
        });

        api.GetCorpusScheduleAsync(3, Arg.Any<DateTime>(), Arg.Any<int?>())
            .Returns(Task.FromResult<CorpusScheduleDto?>(new CorpusScheduleDto
            {
                CorpusId = 3,
                Date = "2026-12-10",
                DayOfWeek = 4,
                Lessons = new List<ScheduleLessonDto> { lesson },
                Groups = new List<CorpusScheduleGroupDto>
                {
                    new()
                    {
                        GroupId = 1,
                        NumberGroup = "102",
                        CourseName = "1 курс",
                        Entries = new List<ScheduleEntryDto>()
                    }
                }
            }));
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                Assert.Fail("Условие не выполнилось за отведённое время.");
            await Task.Delay(10);
        }
    }

    private static void FillRequiredFields(ScheduleEditorViewModel vm)
    {
        vm.SelectedGroup = new GroupDto
        {
            Id = 1, NumberGroup = "102", CourseId = 1, CourseName = "1 курс", CorpusId = 1
        };
        vm.SelectedLesson = new ScheduleLessonDto { Id = 1, Number = 1 };
        vm.SelectedDiscipline = new DisciplineDto { Id = 1, NameDiscipline = "Математика" };
        vm.SelectedTeacher = new TeacherDto { Id = 1, FullName = "Иванова Е. А." };
        vm.SelectedCabinet = new CabinetDto { Id = 1, NumCab = "101" };
    }
}
