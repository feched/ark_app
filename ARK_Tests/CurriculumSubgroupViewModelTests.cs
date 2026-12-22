using ark_app.Models;
using ark_app.Services;
using ark_app.ViewModels;
using NSubstitute;

namespace ARK_Tests;

public class CurriculumSubgroupViewModelTests
{
    [Fact]
    public void CurriculumItemDto_ShowsLabsAndSubgroupWorkloadLabel()
    {
        var item = new CurriculumItemDto
        {
            Index = 1,
            DisciplineName = "Информатика",
            Labs = 30,
            IsSubgrouped = true,
            SemesterLoads = new List<SemesterLoadDto>
            {
                new() { SemesterNumber = 1, Hours = 30 }
            }
        };

        Assert.Equal("Лабораторные/практические: 30 ч.", item.LabsSummary);
        Assert.Equal("60 ч. · по подгруппам", item.WorkloadHoursLabel);
    }

    [Fact]
    public async Task EditItem_RestoresSubgroupFlag_AndSaveSendsIt()
    {
        var api = Substitute.For<IApiClient>();
        var curriculum = new CurriculumDto
        {
            Id = 42,
            SpecializationId = 1,
            SpecializationName = "09.02.11",
            Year = 2026
        };
        var discipline = new DisciplineDto { Id = 5, NameDiscipline = "Информатика" };
        var item = new CurriculumItemDto
        {
            Id = 77,
            Index = 1,
            DisciplineId = 5,
            DisciplineName = "Информатика",
            IsSubgrouped = true,
            Labs = 30,
            SemesterLoads = new List<SemesterLoadDto>
            {
                new() { SemesterNumber = 1, Hours = 30 }
            }
        };
        var detail = new CurriculumDetailDto
        {
            Id = 42,
            SpecializationId = 1,
            SpecializationName = "09.02.11",
            Year = 2026,
            Items = new List<CurriculumItemDto> { item }
        };

        api.GetCurriculaAsync().Returns(new List<CurriculumDto> { curriculum });
        api.GetSpecializationsAsync().Returns(new List<SpecializationDto>());
        api.GetDisciplinesAsync().Returns(new List<DisciplineDto> { discipline });
        api.GetCurriculumAsync(42).Returns(detail);

        CurriculumItemRequest? sent = null;
        api.UpdateCurriculumItemAsync(77, Arg.Any<CurriculumItemRequest>())
            .Returns(call =>
            {
                sent = call.Arg<CurriculumItemRequest>();
                return ApiResult.Ok();
            });

        var vm = new CurriculaViewModel(api)
        {
            SelectedCurriculum = curriculum
        };
        vm.SelectedItem = vm.Items.Single();

        vm.EditItemCommand.Execute(null);

        Assert.True(vm.IsItemEditorOpen);
        Assert.Equal(77, vm.EditingItemId);
        Assert.True(vm.ItemIsSubgrouped);
        Assert.Equal(discipline.Id, vm.ItemDiscipline?.Id);

        await vm.SaveItemCommand.ExecuteAsync(null);

        Assert.NotNull(sent);
        Assert.True(sent!.IsSubgrouped);
        Assert.False(vm.IsItemEditorOpen);
    }

    [Fact]
    public void AddItem_ResetsSubgroupFlag()
    {
        var api = Substitute.For<IApiClient>();
        var curriculum = new CurriculumDto
        {
            Id = 42,
            SpecializationId = 1,
            SpecializationName = "09.02.11",
            Year = 2026
        };
        api.GetCurriculaAsync().Returns(new List<CurriculumDto> { curriculum });
        api.GetSpecializationsAsync().Returns(new List<SpecializationDto>());
        api.GetDisciplinesAsync().Returns(new List<DisciplineDto>
        {
            new() { Id = 5, NameDiscipline = "Информатика" }
        });
        api.GetCurriculumAsync(42).Returns(new CurriculumDetailDto
        {
            Id = 42,
            SpecializationId = 1,
            SpecializationName = "09.02.11",
            Year = 2026
        });

        var vm = new CurriculaViewModel(api)
        {
            SelectedCurriculum = curriculum,
            ItemIsSubgrouped = true
        };

        vm.AddItemCommand.Execute(null);

        Assert.True(vm.IsItemEditorOpen);
        Assert.Null(vm.EditingItemId);
        Assert.False(vm.ItemIsSubgrouped);
    }
}
