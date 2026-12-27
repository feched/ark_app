using ark_app.Models;
using ark_app.Services;
using ark_app.ViewModels;
using NSubstitute;

namespace ARK_Tests;

public class TeacherDisciplineStatsTests
{
    [Fact]
    public async Task SelectDiscipline_LoadsCompletedHoursAndLessonDates()
    {
        var api = Substitute.For<IApiClient>();
        api.GetTeacherDisciplineStatsAsync(7, 1).Returns(new TeacherDisciplineStatsDto
        {
            TeacherId = 7,
            DisciplineId = 1,
            Discipline = "Математика",
            TotalLessons = 6,
            CompletedLessons = 4,
            TotalHours = 6,
            CompletedHours = 4,
            Groups = new List<string> { "207", "208" },
            IsSubgrouped = true,
            Lessons = new List<TeacherLessonDateDto>
            {
                new()
                {
                    EntryId = 1,
                    Date = "2026-12-07",
                    DayOfWeek = 1,
                    LessonNumber = 1,
                    TimeStart = "09:00",
                    TimeEnd = "10:30",
                    GroupNumber = "207",
                    SubgroupNumber = "1",
                    Cabinet = "214",
                    CorpusName = "Корпус 1",
                    Discipline = "Математика"
                },
                new()
                {
                    EntryId = 2,
                    Date = "2026-12-08",
                    DayOfWeek = 2,
                    LessonNumber = 3,
                    TimeStart = "10:40",
                    TimeEnd = "11:20",
                    GroupNumber = "208",
                    Cabinet = "216",
                    Discipline = "Математика",
                    IsReplacement = true,
                    OriginalTeacher = "Иванова Елена Александровна"
                }
            }
        });

        var vm = NewViewModel(api);
        vm.TeacherId = 7;

        await vm.SelectDisciplineCommand.ExecuteAsync(new TeacherDisciplineItemDto
        {
            DisciplineId = 1,
            Discipline = "Математика",
            Groups = new List<string> { "207", "208" }
        });

        Assert.True(vm.HasSelectedDiscipline);
        Assert.Equal("Математика", vm.SelectedDisciplineName);
        Assert.True(vm.HasDisciplineStats);
        Assert.False(vm.HasDisciplineStatsError);
        Assert.Equal("4 ч.", vm.DisciplineStatsCompletedText);
        Assert.Contains("4 урока", vm.DisciplineStatsCompletedSummary);
        Assert.Contains("4 часа", vm.DisciplineStatsCompletedSummary);
        Assert.Contains("6 уроков", vm.DisciplineStatsTotalSummary);
        Assert.Contains("Группы: 207, 208", vm.DisciplineStatsGroupsLine);
        Assert.Equal(2, vm.DisciplineStatsLessons.Count);

        var first = vm.DisciplineStatsLessons[0];
        Assert.Equal("Понедельник, 07.12.2026", first.DateText);
        Assert.Equal("1 урок", first.PairLabel);
        Assert.Equal("09:00–10:30", first.TimeRange);
        Assert.Equal("Группа 207 · подгруппа 1", first.GroupLabel);
        Assert.Equal("Ауд. 214 · Корпус 1", first.CabinetLabel);
        Assert.False(first.HasReplacement);

        var replacement = vm.DisciplineStatsLessons[1];
        Assert.True(replacement.HasReplacement);
        Assert.Equal("Замена вместо: Иванова Елена Александровна", replacement.ReplacementLine);
        Assert.Equal("Группа 208", replacement.GroupLabel);
    }

    [Fact]
    public async Task SelectDiscipline_WhenApiFails_ShowsError()
    {
        var api = Substitute.For<IApiClient>();
        api.GetTeacherDisciplineStatsAsync(7, 2)
            .Returns<Task<TeacherDisciplineStatsDto?>>(_ =>
                Task.FromException<TeacherDisciplineStatsDto?>(new HttpRequestException("network")));

        var vm = NewViewModel(api);
        vm.TeacherId = 7;

        await vm.SelectDisciplineCommand.ExecuteAsync(new TeacherDisciplineItemDto
        {
            DisciplineId = 2,
            Discipline = "Информатика"
        });

        Assert.True(vm.HasSelectedDiscipline);
        Assert.True(vm.HasDisciplineStatsError);
        Assert.Contains("Не удалось загрузить статистику", vm.DisciplineStatsError);
        Assert.False(vm.HasDisciplineStats);
    }

    [Fact]
    public async Task SelectDiscipline_WhenApiReturnsNull_ShowsError()
    {
        var api = Substitute.For<IApiClient>();
        api.GetTeacherDisciplineStatsAsync(7, 3)
            .Returns((TeacherDisciplineStatsDto?)null);

        var vm = NewViewModel(api);
        vm.TeacherId = 7;

        await vm.SelectDisciplineCommand.ExecuteAsync(new TeacherDisciplineItemDto
        {
            DisciplineId = 3,
            Discipline = "Физика"
        });

        Assert.True(vm.HasDisciplineStatsError);
        Assert.Empty(vm.DisciplineStatsLessons);
    }

    [Fact]
    public async Task SelectDiscipline_WithoutTeacherId_ShowsErrorWithoutApiCall()
    {
        var api = Substitute.For<IApiClient>();
        var vm = NewViewModel(api);

        await vm.SelectDisciplineCommand.ExecuteAsync(new TeacherDisciplineItemDto
        {
            DisciplineId = 1,
            Discipline = "Математика"
        });

        Assert.True(vm.HasDisciplineStatsError);
        Assert.Contains("Не удалось определить преподавателя", vm.DisciplineStatsError);
        await api.DidNotReceiveWithAnyArgs()
            .GetTeacherDisciplineStatsAsync(default, default);
    }

    [Fact]
    public async Task ShowDisciplines_WhenTeacherIdUnknown_LoadsScheduleThenDisciplines()
    {
        var api = Substitute.For<IApiClient>();
        api.GetMyTeacherScheduleAsync(Arg.Any<DateTime?>(), Arg.Any<int?>())
            .Returns(new TeacherScheduleDto
            {
                TeacherId = 7,
                TeacherFullName = "Иванова Елена Александровна",
                WeekStart = "2026-12-07",
                Days = new List<ScheduleDayDto>()
            });
        api.GetTeacherDisciplinesAsync(7).Returns(new TeacherDisciplinesDto
        {
            TeacherId = 7,
            Disciplines = new List<TeacherDisciplineItemDto>
            {
                new() { DisciplineId = 1, Discipline = "Математика" }
            }
        });

        var vm = NewViewModel(api);
        await vm.ShowDisciplinesCommand.ExecuteAsync(null);

        Assert.Equal(7, vm.TeacherId);
        Assert.Single(vm.DisciplineItems);
        Assert.False(vm.HasDisciplinesError);
    }

    private static TeacherViewModel NewViewModel(IApiClient api) =>
        new(api, () => Task.CompletedTask, autoLoad: false);
}
