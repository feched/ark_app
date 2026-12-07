using ark_app.Models;
using ark_app.Services;
using ark_app.ViewModels;
using NSubstitute;

namespace ARK_Tests;

public class TeacherViewModelTests
{
    [Fact]
    public async Task Initialize_LoadsTeacherWeekAndPersonalInfo()
    {
        var api = Substitute.For<IApiClient>();
        api.GetMyTeacherScheduleAsync(Arg.Any<DateTime?>(), Arg.Any<int?>())
            .Returns(SampleSchedule());

        var vm = NewViewModel(api);
        await vm.InitializeAsync();

        Assert.False(vm.HasError);
        Assert.Equal("Елена Александровна Иванова", vm.TeacherFullName);
        Assert.Contains("Математика", vm.TeacherDisciplineLine);
        Assert.Contains("Информатика", vm.TeacherDisciplineLine);
        Assert.Equal(6, vm.Days.Count);
        Assert.Equal(2, vm.LessonsThisWeek);
        Assert.Equal(3, vm.HoursThisWeek);
        Assert.Equal("3", vm.HoursThisWeekText);
        Assert.Contains("7 декабря", vm.WeekLabel);
        Assert.DoesNotContain("NaN", vm.WeekSummary);
        await api.Received(1).GetMyTeacherScheduleAsync(Arg.Any<DateTime?>(), 1);
    }

    [Fact]
    public async Task SelectingDay_SwitchesLessonListAndSummary()
    {
        var api = Substitute.For<IApiClient>();
        api.GetMyTeacherScheduleAsync(Arg.Any<DateTime?>(), Arg.Any<int?>())
            .Returns(SampleSchedule());

        var vm = NewViewModel(api);
        await vm.InitializeAsync();

        vm.SelectedDay = vm.Days.Single(d => d.DayOfWeek == 2);
        var tuesday = Assert.Single(vm.Lessons);
        Assert.Equal("Математика", tuesday.Discipline);
        Assert.Equal("Группа 207", tuesday.GroupLabel);
        Assert.Equal("Ауд. 214 · Корпус 1", tuesday.LocationText);
        Assert.Contains("Вторник", vm.SelectedDayTitle);
        Assert.Contains("1 пара", vm.SelectedDaySummary);

        vm.SelectedDay = vm.Days.Single(d => d.DayOfWeek == 3);
        Assert.Empty(vm.Lessons);
        Assert.True(vm.IsScheduleEmpty);
        Assert.Contains("0 пар", vm.SelectedDaySummary);

        vm.SelectedDay = vm.Days.Single(d => d.DayOfWeek == 4);
        var thursday = Assert.Single(vm.Lessons);
        Assert.Equal("Информатика", thursday.Discipline);
        Assert.Equal("Группа 208", thursday.GroupLabel);
    }

    [Fact]
    public async Task WeekCommands_MoveDates_AndKeepSelectedWeekday()
    {
        var api = Substitute.For<IApiClient>();
        api.GetMyTeacherScheduleAsync(Arg.Any<DateTime?>(), Arg.Any<int?>())
            .Returns(SampleSchedule());

        var vm = NewViewModel(api);
        await vm.InitializeAsync();
        vm.SelectedDay = vm.Days.Single(d => d.DayOfWeek == 2);

        vm.PreviousWeekCommand.Execute(null);

        Assert.Equal(2, vm.SelectedDay!.DayOfWeek);
        Assert.Contains("30 ноября", vm.WeekLabel);

        vm.NextWeekCommand.Execute(null);

        Assert.Equal(2, vm.SelectedDay!.DayOfWeek);
        Assert.Contains("7 декабря", vm.WeekLabel);
    }

    [Fact]
    public async Task CurrentLesson_IsHighlighted_WhenTimeMatches()
    {
        var now = DateTime.Now;
        var schedule = SampleSchedule();
        schedule.Days.Single(d => d.DayOfWeek == 2).Entries = new List<ScheduleEntryDto>
        {
            new()
            {
                DayOfWeek = 2,
                LessonNumber = 1,
                TimeStart = "00:00",
                TimeEnd = "23:59",
                Discipline = "Математика",
                GroupNumber = "207",
                Cabinet = "214",
                CorpusName = "Корпус 1"
            }
        };

        var api = Substitute.For<IApiClient>();
        api.GetMyTeacherScheduleAsync(Arg.Any<DateTime?>(), Arg.Any<int?>())
            .Returns(schedule);

        var vm = NewViewModel(api);
        await vm.InitializeAsync();

        // Подставляем «сегодняшний» день недели с датой текущего дня.
        vm.SelectedDay = new TeacherDayTabViewModel
        {
            DayOfWeek = 2,
            Date = now.Date,
            ShortTitle = "Вт",
            DateText = now.ToString("dd")
        };

        var lesson = Assert.Single(vm.Lessons);
        Assert.True(lesson.IsCurrent);
        Assert.True(lesson.HasStatus);
        Assert.Equal("Идёт сейчас", lesson.StatusText);
        Assert.Equal("#E7F4F0", lesson.Background);
    }

    [Fact]
    public async Task Initialize_WhenApiReturnsNull_ShowsErrorAndEmptyState()
    {
        var api = Substitute.For<IApiClient>();
        api.GetMyTeacherScheduleAsync(Arg.Any<DateTime?>(), Arg.Any<int?>())
            .Returns((TeacherScheduleDto?)null);

        var vm = NewViewModel(api);
        await vm.InitializeAsync();

        Assert.True(vm.HasError);
        Assert.True(vm.IsScheduleEmpty);
        Assert.Empty(vm.Days);
        Assert.Empty(vm.Lessons);
    }

    [Fact]
    public void ShowDisciplines_HidesSchedule_AndShowsPlaceholder()
    {
        var vm = NewViewModel(Substitute.For<IApiClient>());

        vm.ShowDisciplinesCommand.Execute(null);

        Assert.False(vm.IsScheduleVisible);
        Assert.NotNull(vm.CurrentPage);
        Assert.Equal("Дисциплины", vm.CurrentSection);

        vm.ShowScheduleCommand.Execute(null);

        Assert.True(vm.IsScheduleVisible);
        Assert.Null(vm.CurrentPage);
        Assert.Equal("Моё расписание", vm.CurrentSection);
    }

    private static TeacherViewModel NewViewModel(IApiClient api) =>
        new(api, () => Task.CompletedTask, autoLoad: false);

    private static TeacherScheduleDto SampleSchedule()
    {
        var days = Enumerable.Range(1, 6)
            .Select(day => new ScheduleDayDto { DayOfWeek = day })
            .ToList();

        days.Single(d => d.DayOfWeek == 2).Entries = new List<ScheduleEntryDto>
        {
            new()
            {
                Id = 1,
                DayOfWeek = 2,
                LessonId = 1,
                LessonNumber = 1,
                TimeStart = "09:00",
                TimeEnd = "10:30",
                DisciplineId = 1,
                Discipline = "Математика",
                GroupId = 1,
                GroupNumber = "207",
                CabinetId = 1,
                Cabinet = "214",
                CorpusName = "Корпус 1",
                SemesterNumber = 1
            }
        };

        days.Single(d => d.DayOfWeek == 4).Entries = new List<ScheduleEntryDto>
        {
            new()
            {
                Id = 2,
                DayOfWeek = 4,
                LessonId = 2,
                LessonNumber = 2,
                TimeStart = "10:40",
                TimeEnd = "12:10",
                DisciplineId = 2,
                Discipline = "Информатика",
                GroupId = 2,
                GroupNumber = "208",
                CabinetId = 2,
                Cabinet = "216",
                CorpusName = "Корпус 1",
                SemesterNumber = 1
            }
        };

        return new TeacherScheduleDto
        {
            TeacherId = 7,
            TeacherName = "Е. А. Иванова",
            TeacherFullName = "Елена Александровна Иванова",
            Disciplines = new List<string> { "Математика", "Информатика" },
            SemesterNumber = 1,
            WeekStart = "2026-12-07",
            Days = days
        };
    }
}
