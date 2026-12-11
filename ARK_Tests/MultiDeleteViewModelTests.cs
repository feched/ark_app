using ark_app.Models;
using ark_app.Services;
using ark_app.ViewModels;
using NSubstitute;

namespace ARK_Tests;

public class MultiDeleteViewModelTests
{
    [Fact]
    public async Task Users_Delete_WithMultipleSelected_DeletesEveryUser()
    {
        var api = Substitute.For<IApiClient>();
        api.GetUsersAsync().Returns(new List<UserDto>());
        api.GetRolesAsync().Returns(new List<RoleDto>());
        api.DeleteAsync("users", Arg.Any<int>(), true).Returns(ApiResult.Ok());

        var vm = new UsersViewModel(api);
        vm.SelectedUsers.Add(new UserDto { Id = 1, LastName = "Иванов", FirstName = "Иван" });
        vm.SelectedUsers.Add(new UserDto { Id = 2, LastName = "Петрова", FirstName = "Анна" });

        Assert.True(vm.HasSelectedUsers);

        await vm.DeleteCommand.ExecuteAsync(null);

        Assert.True(vm.IsDeleteOpen);
        Assert.Contains("2", vm.DeleteMessage);

        await vm.ConfirmDeleteCommand.ExecuteAsync(null);

        await api.Received(2).DeleteAsync("users", Arg.Any<int>(), true);
    }

    [Fact]
    public async Task Discipline_Delete_WithMultipleUnlinked_DeletesEveryDiscipline()
    {
        var api = Substitute.For<IApiClient>();
        api.GetDisciplinesAsync().Returns(new List<DisciplineDto>());
        api.GetGroupsAsync().Returns(new List<GroupDto>());
        api.GetSubgroupsAsync().Returns(new List<SubgroupDto>());
        api.GetCorpusesAsync().Returns(new List<CorpusDto>());
        api.GetCoursesAsync().Returns(new List<CourseDto>());
        api.GetSpecializationsAsync().Returns(new List<SpecializationDto>());
        api.DeleteAsync("disciplines", Arg.Any<int>(), true).Returns(ApiResult.Ok());

        var vm = new AcademicProcessViewModel(api);
        vm.SelectedDisciplines.Add(new DisciplineDto { Id = 10, NameDiscipline = "Математика" });
        vm.SelectedDisciplines.Add(new DisciplineDto { Id = 11, NameDiscipline = "Физика" });

        await vm.DeleteDisciplineCommand.ExecuteAsync(null);
        await vm.ConfirmDeleteCommand.ExecuteAsync(null);

        await api.Received(2).DeleteAsync("disciplines", Arg.Any<int>(), true);
    }

    [Fact]
    public async Task Discipline_Delete_LinkedToCurriculum_IsBlockedWithMessage()
    {
        var api = Substitute.For<IApiClient>();
        api.GetDisciplinesAsync().Returns(new List<DisciplineDto>());
        api.GetGroupsAsync().Returns(new List<GroupDto>());
        api.GetSubgroupsAsync().Returns(new List<SubgroupDto>());
        api.GetCorpusesAsync().Returns(new List<CorpusDto>());
        api.GetCoursesAsync().Returns(new List<CourseDto>());
        api.GetSpecializationsAsync().Returns(new List<SpecializationDto>());

        var vm = new AcademicProcessViewModel(api);
        vm.SelectedDisciplines.Add(new DisciplineDto
        {
            Id = 12,
            NameDiscipline = "Архитектура",
            CurriculumCount = 3
        });

        await vm.DeleteDisciplineCommand.ExecuteAsync(null);

        Assert.False(vm.IsDeleteOpen);
        Assert.Contains("учебному плану", vm.ErrorMessage);
        await api.DidNotReceive().DeleteAsync("disciplines", Arg.Any<int>(), Arg.Any<bool>());
    }

    [Fact]
    public async Task Curricula_Delete_WithMultipleSelected_DeletesEveryPlan()
    {
        var api = Substitute.For<IApiClient>();
        api.GetCurriculaAsync().Returns(new List<CurriculumDto>());
        api.GetSpecializationsAsync().Returns(new List<SpecializationDto>());
        api.GetDisciplinesAsync().Returns(new List<DisciplineDto>());
        api.DeleteAsync("curricula", Arg.Any<int>(), true).Returns(ApiResult.Ok());

        var vm = new CurriculaViewModel(api);
        vm.SelectedCurricula.Add(new CurriculumDto
        {
            Id = 21,
            SpecializationName = "Архитектура",
            Year = 2026
        });
        vm.SelectedCurricula.Add(new CurriculumDto
        {
            Id = 22,
            SpecializationName = "Строительство",
            Year = 2026
        });

        await vm.DeletePlanCommand.ExecuteAsync(null);
        Assert.True(vm.IsDeleteOpen);

        await vm.ConfirmDeleteCommand.ExecuteAsync(null);

        await api.Received(2).DeleteAsync("curricula", Arg.Any<int>(), true);
    }
}
