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
        await api.Received(1).GetMyTeacherScheduleAsync(
            Arg.Any<DateTime?>(), Arg.Is<int?>(semester => semester == null));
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
        Assert.Contains("1 урок", vm.SelectedDaySummary);

        vm.SelectedDay = vm.Days.Single(d => d.DayOfWeek == 3);
        Assert.Empty(vm.Lessons);
        Assert.True(vm.IsScheduleEmpty);
        Assert.Contains("0 уроков", vm.SelectedDaySummary);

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

    // Правка 3: регрессионный тест гонки загрузки. Пока первый запрос ещё не
    // завершён, смена даты на другую неделю ОБЯЗАНА запустить новый запрос
    // (раньше он молча отбрасывался из-за `if (IsLoading) return;`), а
    // устаревший ответ не должен перезаписывать актуальную неделю.
    [Fact]
    public async Task ChangingDateDuringLoad_StartsNewRequest_AndStaleResponseDoesNotOverwrite()
    {
        var first = new TaskCompletionSource<TeacherScheduleDto?>();
        var second = new TaskCompletionSource<TeacherScheduleDto?>();
        var calls = 0;

        var api = Substitute.For<IApiClient>();
        api.GetMyTeacherScheduleAsync(Arg.Any<DateTime?>(), Arg.Any<int?>())
            .Returns(_ =>
            {
                calls++;
                return calls == 1 ? first.Task : second.Task;
            });

        var vm = NewViewModel(api);
        var firstLoad = vm.InitializeAsync();
        Assert.True(vm.IsLoading);
        Assert.Equal(1, calls);

        var currentDate = vm.SelectedDate!.Value.Date;
        var nextWeekDate = currentDate.AddDays(14);
        var expectedWeekStart = StartOfWeek(nextWeekDate);

        vm.SelectedDate = new DateTimeOffset(nextWeekDate);

        // Главное: новый запрос не отброшен, хотя предыдущий ещё идёт.
        Assert.Equal(2, calls);

        var latestSchedule = SampleScheduleForWeek(expectedWeekStart);
        second.SetResult(latestSchedule);

        await WaitUntilAsync(() => !vm.IsLoading && vm.Days.Count > 0);
        Assert.Equal(expectedWeekStart, vm.Days[0].Date);
        Assert.Equal(6, vm.Days.Count);

        // Устаревший ответ приходит позже и игнорируется.
        var staleWeekStart = StartOfWeek(currentDate);
        first.SetResult(SampleScheduleForWeek(staleWeekStart));
        await firstLoad;
        await Task.Delay(30);

        Assert.Equal(expectedWeekStart, vm.Days[0].Date);
        Assert.False(vm.HasError);
    }

    [Fact]
    public async Task Initialize_WhenFirstCallFails_ReloadCommandRetriesAndLoads()
    {
        var calls = 0;
        var api = Substitute.For<IApiClient>();
        api.GetMyTeacherScheduleAsync(Arg.Any<DateTime?>(), Arg.Any<int?>())
            .Returns(_ =>
            {
                calls++;
                return calls == 1
                    ? Task.FromException<TeacherScheduleDto?>(new HttpRequestException("network"))
                    : Task.FromResult<TeacherScheduleDto?>(SampleSchedule());
            });

        var vm = NewViewModel(api);
        await vm.InitializeAsync();

        Assert.True(vm.HasError);
        Assert.Empty(vm.Days);

        await vm.ReloadScheduleCommand.ExecuteAsync(null);

        Assert.False(vm.HasError);
        Assert.Equal(6, vm.Days.Count);
        Assert.Equal(1, vm.Days.Single(d => d.DayOfWeek == 2).LessonCount);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task RefreshFailure_KeepsPreviouslyLoadedScheduleVisible()
    {
        var calls = 0;
        var api = Substitute.For<IApiClient>();
        api.GetMyTeacherScheduleAsync(Arg.Any<DateTime?>(), Arg.Any<int?>())
            .Returns(_ =>
            {
                calls++;
                return calls == 1
                    ? Task.FromResult<TeacherScheduleDto?>(SampleSchedule())
                    : Task.FromException<TeacherScheduleDto?>(new HttpRequestException("network"));
            });

        var vm = NewViewModel(api);
        await vm.InitializeAsync();
        Assert.False(vm.HasError);
        Assert.Equal(6, vm.Days.Count);

        await vm.InitializeAsync();

        Assert.True(vm.HasError);
        // Ранее загруженное расписание не стёрто разовой ошибкой.
        Assert.Equal(6, vm.Days.Count);
        Assert.Equal(2, vm.LessonsThisWeek);
    }

    [Fact]
    public async Task SelectingSunday_ShowsEmptySundayInsteadOfMonday()
    {
        var api = Substitute.For<IApiClient>();
        api.GetMyTeacherScheduleAsync(Arg.Any<DateTime?>(), Arg.Any<int?>())
            .Returns(SampleSchedule());

        var vm = NewViewModel(api);
        await vm.InitializeAsync();

        // 2026-12-13 — воскресенье той же недели, что и WeekStart=2026-12-07.
        vm.SelectedDate = new DateTimeOffset(new DateTime(2026, 12, 13));

        Assert.Null(vm.SelectedDay);
        Assert.True(vm.IsScheduleEmpty);
        Assert.Empty(vm.Lessons);
        Assert.Contains("Воскресенье", vm.SelectedDayTitle);
        Assert.Contains("13 декабря", vm.SelectedDayTitle);
    }

    [Fact]
    public async Task Initialize_LoadsYearHeatmapAfterSchedule()
    {
        var api = Substitute.For<IApiClient>();
        api.GetMyTeacherScheduleAsync(Arg.Any<DateTime?>(), Arg.Any<int?>())
            .Returns(SampleSchedule());

        var year = DateTime.Today.Year;
        api.GetTeacherYearStatsAsync(7, year).Returns(new TeacherYearStatsDto
        {
            TeacherId = 7,
            Year = year,
            TotalLessons = 3,
            Days = new List<TeacherDayLessonCountDto>
            {
                new() { Date = new DateOnly(year, 1, 15).ToString("yyyy-MM-dd"), LessonsCount = 2 },
                new() { Date = new DateOnly(year, 1, 16).ToString("yyyy-MM-dd"), LessonsCount = 1 }
            }
        });

        var vm = NewViewModel(api);
        await vm.InitializeAsync();
        await WaitUntilAsync(() => !vm.IsHeatmapLoading && vm.HeatmapWeeks.Count > 0);

        Assert.True(vm.HasHeatmap);
        Assert.Null(vm.HeatmapError);
        Assert.Equal(year.ToString(), vm.HeatmapYearLabel);
        Assert.Contains("3 урока", vm.HeatmapSummary);
        Assert.Equal(53, vm.HeatmapWeeks.Count);
        Assert.All(vm.HeatmapWeeks, w => Assert.Equal(7, w.Days.Count));
        Assert.Equal(9, vm.HeatmapLegend.Count);
        Assert.Equal(9, vm.HeatmapLegend.Select(l => l.Color).Distinct().Count());

        var jan15 = vm.HeatmapWeeks.SelectMany(w => w.Days)
            .Single(d => d.Date == new DateOnly(year, 1, 15));
        Assert.Equal(2, jan15.LessonCount);
        Assert.Equal(TeacherHeatmapColors.ColorFor(2), jan15.Color);
        Assert.Contains("2 урока", jan15.Tooltip);
    }

    private static DateTime StartOfWeek(DateTime date)
    {
        var offset = ((int)date.DayOfWeek + 6) % 7;
        return date.Date.AddDays(-offset);
    }

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 2000)
    {
        var started = Environment.TickCount64;
        while (!condition())
        {
            if (Environment.TickCount64 - started > timeoutMs)
                throw new TimeoutException("Условие не выполнилось за отведённое время.");
            await Task.Delay(10);
        }
    }

    private static TeacherScheduleDto SampleScheduleForWeek(DateTime weekStart, string discipline = "Математика")
    {
        var days = Enumerable.Range(1, 6)
            .Select(day => new ScheduleDayDto
            {
                DayOfWeek = day,
                Date = weekStart.AddDays(day - 1).ToString("yyyy-MM-dd")
            })
            .ToList();

        days.Single(d => d.DayOfWeek == 2).Entries = new List<ScheduleEntryDto>
        {
            new()
            {
                DayOfWeek = 2,
                LessonNumber = 1,
                TimeStart = "09:00",
                TimeEnd = "10:30",
                DisciplineId = 1,
                Discipline = discipline,
                GroupNumber = "207",
                Cabinet = "214",
                CorpusName = "Корпус 1"
            }
        };

        return new TeacherScheduleDto
        {
            TeacherId = 7,
            TeacherName = "Иванова Е. А.",
            TeacherFullName = "Иванова Елена Александровна",
            Disciplines = new List<string> { discipline },
            SemesterNumber = 1,
            WeekStart = weekStart.ToString("yyyy-MM-dd"),
            Days = days
        };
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
