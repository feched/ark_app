using ark_app.Models;
using ark_app.Services;
using ark_app.ViewModels;
using NSubstitute;

namespace ARK_Tests;

public class WorkloadViewModelTests
{
    [Fact]
    public async Task AddWorkload_ForSubgroupedPractice_SendsLessonTypeGroupAndSubgroup()
    {
        var api = Substitute.For<IApiClient>();
        SetupApi(api, new List<WorkloadDto>());
        WorkloadRequest? captured = null;
        api.CreateWorkloadAsync(Arg.Do<WorkloadRequest>(r => captured = r))
            .Returns(ApiResult.Ok());

        var vm = new WorkloadViewModel(api);
        await WaitUntilAsync(() =>
            vm.SelectedDiscipline is not null &&
            vm.SelectedGroup is not null &&
            vm.SelectedSubgroup is not null);

        vm.SelectedLessonType = vm.LessonTypes.Single(t => t.Code == "Practice");
        Assert.True(vm.ShowSubgroupSelector);

        await vm.AddWorkloadCommand.ExecuteAsync(null);

        Assert.Null(vm.ErrorMessage);
        Assert.NotNull(captured);
        Assert.Equal(1, captured!.TeacherId);
        Assert.Equal(3, captured.DisciplineId);
        Assert.Equal(5, captured.CurriculumId);
        Assert.Equal(7, captured.GroupId);
        Assert.Equal("Practice", captured.LessonType);
        Assert.Equal(11, captured.SubgroupId);
        Assert.Equal(1, captured.SemesterNumber);
    }

    [Fact]
    public async Task AddWorkload_SelectedSemesterFromPlan_IsSentToApi()
    {
        var api = Substitute.For<IApiClient>();
        SetupApi(api, new List<WorkloadDto>());
        WorkloadRequest? captured = null;
        api.CreateWorkloadAsync(Arg.Do<WorkloadRequest>(r => captured = r))
            .Returns(ApiResult.Ok());

        var vm = new WorkloadViewModel(api);
        await WaitUntilAsync(() =>
            vm.SelectedDiscipline is not null &&
            vm.SelectedSemester is not null);

        Assert.Equal(new[] { 1, 2 }, vm.Semesters.Select(s => s.Number).ToArray());
        Assert.Equal("1 семестр", vm.Semesters[0].Name);

        vm.SelectedSemester = vm.Semesters.Single(s => s.Number == 2);
        await vm.AddWorkloadCommand.ExecuteAsync(null);

        Assert.Null(vm.ErrorMessage);
        Assert.NotNull(captured);
        Assert.Equal(2, captured!.SemesterNumber);
    }

    [Fact]
    public async Task AddWorkload_WhenServerRejectsHours_ShowsServerError()
    {
        var api = Substitute.For<IApiClient>();
        SetupApi(api, new List<WorkloadDto>());
        api.CreateWorkloadAsync(Arg.Any<WorkloadRequest>())
            .Returns(ApiResult.Fail("Превышен лимит часов по теории: план 20 ч, уже распределено 20 ч."));

        var vm = new WorkloadViewModel(api);
        await WaitUntilAsync(() =>
            vm.SelectedDiscipline is not null &&
            vm.SelectedGroup is not null);

        await vm.AddWorkloadCommand.ExecuteAsync(null);

        Assert.Contains("Превышен лимит часов", vm.ErrorMessage);
    }

    [Fact]
    public async Task WorkloadsSummary_ShowsThreeRowsAndTotal80Hours()
    {
        var api = Substitute.For<IApiClient>();
        SetupApi(api, new List<WorkloadDto>
        {
            new()
            {
                Id = 1, TeacherId = 1, TeacherName = "Иванова Е. А.",
                DisciplineId = 3, DisciplineName = "Математика", CurriculumId = 5,
                TotalQuantityHours = 20, LessonType = "Theory", LessonTypeName = "Теория",
                IsSubgrouped = true
            },
            new()
            {
                Id = 2, TeacherId = 2, TeacherName = "Петров А. В.",
                DisciplineId = 3, DisciplineName = "Математика", CurriculumId = 5,
                TotalQuantityHours = 30, LessonType = "Practice", LessonTypeName = "Практика",
                SubgroupId = 11, SubgroupNumber = "1", IsSubgrouped = true
            },
            new()
            {
                Id = 3, TeacherId = 4, TeacherName = "Сидоров С. П.",
                DisciplineId = 3, DisciplineName = "Математика", CurriculumId = 5,
                TotalQuantityHours = 30, LessonType = "Practice", LessonTypeName = "Практика",
                SubgroupId = 12, SubgroupNumber = "2", IsSubgrouped = true
            }
        });

        var vm = new WorkloadViewModel(api);
        await WaitUntilAsync(() => vm.Workloads.Count == 3 && vm.SelectedDiscipline is not null);

        Assert.Contains("3", vm.WorkloadsSummary);
        Assert.Contains("80 ч", vm.WorkloadsSummary);
        Assert.Contains("Теория — 20 ч (вся группа)",
            vm.Workloads[0].HoursLabel);
        Assert.Contains("Практика — 30 ч (подгруппа 1)",
            vm.Workloads[1].HoursLabel);
    }

    private static void SetupApi(IApiClient api, List<WorkloadDto> workloads)
    {
        api.GetTeachersAsync().Returns(new List<TeacherDto>
        {
            new() { Id = 1, FullName = "Иванова Е. А." }
        });
        api.GetCurriculaAsync().Returns(new List<CurriculumDto>
        {
            new() { Id = 5, Name = "План", SpecializationName = "09.02.07", Year = 2026 }
        });
        api.GetWorkloadsAsync().Returns(workloads);
        api.GetGroupsAsync().Returns(new List<GroupDto>
        {
            new() { Id = 7, NumberGroup = "101" }
        });
        api.GetSubgroupsAsync(7).Returns(new List<SubgroupDto>
        {
            new() { Id = 11, GroupId = 7, NumberSubgroup = "1" },
            new() { Id = 12, GroupId = 7, NumberSubgroup = "2" }
        });
        api.GetCurriculumAsync(5).Returns(new CurriculumDetailDto
        {
            Id = 5,
            Name = "План",
            Items = new List<CurriculumItemDto>
            {
                new()
                {
                    Id = 1,
                    Index = 1,
                    DisciplineId = 3,
                    DisciplineName = "Математика",
                    IsSubgrouped = true,
                    Theory = 20,
                    Labs = 30,
                    SemesterLoads = new List<SemesterLoadDto>
                    {
                        new() { SemesterNumber = 1, Hours = 20 },
                        new() { SemesterNumber = 2, Hours = 30 }
                    }
                }
            }
        });
    }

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
}
