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
        Assert.Equal("Иванова Елена Александровна", vm.TeacherFullName);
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
    public async Task DayCommands_MoveSelectedDateByOneDay()
    {
        var api = Substitute.For<IApiClient>();
        api.GetMyTeacherScheduleAsync(Arg.Any<DateTime?>(), Arg.Any<int?>())
            .Returns(SampleSchedule());

        var vm = NewViewModel(api);
        await vm.InitializeAsync();
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 8));

        vm.NextDayCommand.Execute(null);

        Assert.Equal(new DateTime(2026, 12, 9), vm.SelectedDate!.Value.Date);

        vm.PreviousDayCommand.Execute(null);

        Assert.Equal(new DateTime(2026, 12, 8), vm.SelectedDate!.Value.Date);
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
    public async Task ShowDisciplines_LoadsTeacherDisciplinesInSection()
    {
        var api = Substitute.For<IApiClient>();
        api.GetTeacherDisciplinesAsync(7).Returns(new TeacherDisciplinesDto
        {
            TeacherId = 7,
            TeacherName = "Иванова Елена Александровна",
            Disciplines = new List<TeacherDisciplineItemDto>
            {
                new()
                {
                    DisciplineId = 1,
                    Discipline = "Математика",
                    Groups = new List<string> { "207", "208" },
                    TotalHours = 60,
                    IsSubgrouped = true
                }
            }
        });

        var vm = NewViewModel(api);
        vm.TeacherId = 7;

        await vm.ShowDisciplinesCommand.ExecuteAsync(null);

        Assert.False(vm.IsScheduleVisible);
        Assert.True(vm.IsDisciplinesVisible);
        Assert.False(vm.IsProfileVisible);
        Assert.Equal("Мои дисциплины", vm.CurrentSection);
        var discipline = Assert.Single(vm.DisciplineItems);
        Assert.True(discipline.HasHours);
        Assert.Equal("60 ч.", discipline.HoursValueLabel);
        Assert.Equal("60 ч. · по подгруппам", discipline.HoursLabel);
        Assert.Equal("по подгруппам", discipline.SubgroupMarker);

        vm.ShowScheduleCommand.Execute(null);

        Assert.True(vm.IsScheduleVisible);
        Assert.False(vm.IsDisciplinesVisible);
        Assert.Equal("Моё расписание", vm.CurrentSection);
    }

    [Fact]
    public async Task ShowDisciplines_LoadsReplacementsAndExtraHours()
    {
        var api = Substitute.For<IApiClient>();
        api.GetTeacherDisciplinesAsync(7).Returns(new TeacherDisciplinesDto
        {
            TeacherId = 7,
            TeacherName = "Петров Пётр Петрович",
            Disciplines = new List<TeacherDisciplineItemDto>
            {
                new()
                {
                    DisciplineId = 1,
                    Discipline = "Математика",
                    Groups = new List<string> { "207" },
                    TotalHours = 5
                }
            },
            Replacements = new List<TeacherReplacementDto>
            {
                new()
                {
                    EntryId = 42,
                    DisciplineId = 1,
                    Discipline = "Математика",
                    GroupNumber = "207",
                    Date = "2026-12-21",
                    LessonNumber = 3,
                    TimeStart = "10:40",
                    TimeEnd = "11:20",
                    OriginalTeacher = "Иванова Елена Александровна"
                }
            }
        });

        var vm = NewViewModel(api);
        vm.TeacherId = 7;

        await vm.ShowDisciplinesCommand.ExecuteAsync(null);

        Assert.True(vm.HasReplacements);
        var replacement = Assert.Single(vm.Replacements);
        Assert.Equal("Математика · группа 207", replacement.Title);
        Assert.Contains("21.12.2026", replacement.WhenLabel);
        Assert.Contains("3 урок", replacement.WhenLabel);
        Assert.Equal("Вместо: Иванова Елена Александровна", replacement.OriginalTeacherLine);
        Assert.Equal("5 ч.", Assert.Single(vm.DisciplineItems).HoursValueLabel);
    }

    [Fact]
    public void ReplacementLessonCard_HighlightsOrangeAndShowsReplacement()
    {
        var card = new TeacherLessonCardViewModel
        {
            Entry = new ScheduleEntryDto
            {
                Discipline = "Математика",
                GroupNumber = "207",
                LessonNumber = 3,
                TimeStart = "10:40",
                TimeEnd = "11:20",
                TeacherId = 5,
                Teacher = "Иванова Е. А.",
                ReplacementTeacherId = 7,
                ReplacementTeacher = "Петров П. П.",
                IsReplacement = true
            }
        };

        Assert.True(card.IsReplacement);
        Assert.True(card.HasStatus);
        Assert.Equal("Замена: Петров П. П.", card.StatusText);
        Assert.Equal("#FFF3E6", card.Background);
        Assert.Equal("#D98032", card.BorderBrush);
        Assert.Equal("#D98032", card.AccentBrush);
    }

    [Fact]
    public void ShowProfile_OpensProfileSection()
    {
        var vm = NewViewModel(Substitute.For<IApiClient>());

        vm.ShowProfileCommand.Execute(null);

        Assert.True(vm.IsProfileVisible);
        Assert.False(vm.IsScheduleVisible);
        Assert.False(vm.IsDisciplinesVisible);
        Assert.Equal("Профиль", vm.CurrentSection);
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
            TeacherName = "Иванова Е. А.",
            TeacherFullName = "Иванова Елена Александровна",
            Disciplines = new List<string> { "Математика", "Информатика" },
            SemesterNumber = 1,
            WeekStart = "2026-12-07",
            Days = days
        };
    }
}
