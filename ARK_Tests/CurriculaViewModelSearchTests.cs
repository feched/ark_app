using ark_app.Models;
using ark_app.Services;
using ark_app.ViewModels;
using NSubstitute;

namespace ARK_Tests;

public class CurriculaViewModelSearchTests
{
    [Fact]
    public async Task Search_FiltersByAllFields_AndUpdatesSummaryAndEmptyState()
    {
        var api = Substitute.For<IApiClient>();
        var items = new[]
        {
            Item(1, 1, "МДК.02.02", "Разработка модулей",
                new SemesterLoadDto { SemesterNumber = 1, Hours = 40 }),
            Item(2, 2, "ОГСЭ.01", "История",
                new SemesterLoadDto { SemesterNumber = 1, Hours = 10, IsTest = true }),
            Item(3, 3, "ЕН.01", "Математика",
                new SemesterLoadDto { SemesterNumber = 2, Hours = 20 })
        };
        var vm = await NewViewModelAsync(api, items);

        Assert.Equal(3, vm.Items.Count);
        Assert.False(vm.HasSearch);
        Assert.Equal("Дисциплин: 3", vm.ItemsSummary);
        Assert.False(vm.HasEmptyItems);

        // Индекс: точки и пробелы не важны.
        vm.SearchText = "мдк 02 02";
        var byCode = Assert.Single(vm.Items);
        Assert.Equal(1, byCode.Id);
        Assert.True(vm.HasSearch);
        Assert.Equal("Найдено: 1 из 3", vm.ItemsSummary);

        vm.SearchText = "математ";
        Assert.Equal(3, Assert.Single(vm.Items).Id);

        // Аттестация из семестровых нагрузок.
        vm.SearchText = "зач";
        Assert.Equal(2, Assert.Single(vm.Items).Id);

        // Часы из сводки нагрузок.
        vm.SearchText = "20 ч";
        Assert.Equal(3, Assert.Single(vm.Items).Id);

        vm.SearchText = "ЕН01";
        Assert.Equal(3, Assert.Single(vm.Items).Id);

        vm.SearchText = "физика";
        Assert.Empty(vm.Items);
        Assert.True(vm.HasSearch);
        Assert.True(vm.HasEmptyItems);
        Assert.Equal("Найдено: 0 из 3", vm.ItemsSummary);
        Assert.Contains("ничего не найдено", vm.EmptyItemsMessage);

        vm.SearchText = string.Empty;
        Assert.Equal(new[] { 1, 2, 3 }, vm.Items.Select(i => i.Id));
        Assert.False(vm.HasSearch);
        Assert.False(vm.HasEmptyItems);
        Assert.Equal("Дисциплин: 3", vm.ItemsSummary);
    }

    [Fact]
    public async Task Search_PreservesSelectionOnlyForVisibleItems()
    {
        var api = Substitute.For<IApiClient>();
        var items = new[]
        {
            Item(1, 1, "ЕН.01", "Математика",
                new SemesterLoadDto { SemesterNumber = 1, Hours = 20 }),
            Item(2, 2, "ЕН.02", "Математический анализ",
                new SemesterLoadDto { SemesterNumber = 1, Hours = 30 }),
            Item(3, 3, "ОГСЭ.01", "История",
                new SemesterLoadDto { SemesterNumber = 1, Hours = 10 })
        };
        var vm = await NewViewModelAsync(api, items);

        vm.SelectedItem = vm.Items[1];
        vm.SelectedPlanItems.Add(vm.Items[0]);
        vm.SelectedPlanItems.Add(vm.Items[1]);
        vm.SelectedPlanItems.Add(vm.Items[2]);
        Assert.True(vm.HasSelectedItem);
        Assert.True(vm.HasSelectedPlanItems);

        vm.SearchText = "математ";
        Assert.Equal(new[] { 1, 2 }, vm.Items.Select(i => i.Id));
        Assert.Equal(2, vm.SelectedItem?.Id);
        Assert.Equal(new[] { 1, 2 }, vm.SelectedPlanItems.Select(i => i.Id));
        Assert.True(vm.HasSelectedItem);
        Assert.True(vm.HasSelectedPlanItems);

        vm.SearchText = "анализ";
        Assert.Equal(2, Assert.Single(vm.Items).Id);
        Assert.Equal(2, vm.SelectedItem?.Id);
        Assert.Equal(2, Assert.Single(vm.SelectedPlanItems).Id);

        vm.SearchText = "истор";
        Assert.Equal(3, Assert.Single(vm.Items).Id);
        Assert.Null(vm.SelectedItem);
        Assert.False(vm.HasSelectedItem);
        Assert.Empty(vm.SelectedPlanItems);
        Assert.False(vm.HasSelectedPlanItems);

        // Возврат к прежнему запросу не воскрешает скрытый выбор.
        vm.SearchText = "математ";
        Assert.Equal(new[] { 1, 2 }, vm.Items.Select(i => i.Id));
        Assert.Null(vm.SelectedItem);
        Assert.Empty(vm.SelectedPlanItems);

        vm.SearchText = string.Empty;
        Assert.Equal(new[] { 1, 2, 3 }, vm.Items.Select(i => i.Id));
        Assert.Null(vm.SelectedItem);
        Assert.Empty(vm.SelectedPlanItems);
    }

    [Fact]
    public async Task Search_EmptyPlan_ShowsEmptyStateMessage()
    {
        var api = Substitute.For<IApiClient>();
        var vm = await NewViewModelAsync(api, Array.Empty<CurriculumItemDto>());

        Assert.True(vm.HasEmptyItems);
        Assert.Equal("Дисциплин: 0", vm.ItemsSummary);
        Assert.Equal("В учебном плане пока нет дисциплин.", vm.EmptyItemsMessage);
        Assert.False(vm.HasSearch);

        vm.SearchText = "математ";
        Assert.True(vm.HasSearch);
        Assert.True(vm.HasEmptyItems);
        Assert.Contains("ничего не найдено", vm.EmptyItemsMessage);
    }

    [Fact]
    public async Task Search_FindsYoWithE_AndTotalHoursFromTotalSummary()
    {
        var api = Substitute.For<IApiClient>();
        var items = new[]
        {
            new CurriculumItemDto
            {
                Id = 1,
                Index = 1,
                Code = "ОГСЭ.01",
                DisciplineId = 1,
                DisciplineName = "История",
                TotalLoad = 60,
                SemesterLoads = new List<SemesterLoadDto>
                {
                    new() { SemesterNumber = 1, Hours = 40, IsTest = true }
                }
            },
            new CurriculumItemDto
            {
                Id = 2,
                Index = 2,
                Code = "ЕН.01",
                DisciplineId = 2,
                DisciplineName = "Математика",
                TotalLoad = 30,
                SemesterLoads = new List<SemesterLoadDto>
                {
                    new() { SemesterNumber = 1, Hours = 30 }
                }
            }
        };
        var vm = await NewViewModelAsync(api, items);

        // «зачет» без ё находит «Зачёт» в сводке аттестации.
        vm.SearchText = "зачет";
        Assert.Equal(1, Assert.Single(vm.Items).Id);

        // Часы из итоговой строки «60 ч.» находятся, даже если семестры меньше.
        vm.SearchText = "60 ч";
        var byTotal = Assert.Single(vm.Items);
        Assert.Equal(1, byTotal.Id);
        Assert.Equal("60 ч.", byTotal.TotalSummary);
        Assert.Equal("Найдено: 1 из 2", vm.ItemsSummary);

        // Команда очистки возвращает полный список и снимает пустое состояние.
        vm.SearchText = "нет-такой-дисциплины";
        Assert.True(vm.HasEmptyItems);
        Assert.Contains("ничего не найдено", vm.EmptyItemsMessage);

        vm.ClearSearchCommand.Execute(null);
        Assert.Equal(string.Empty, vm.SearchText);
        Assert.Equal(new[] { 1, 2 }, vm.Items.Select(i => i.Id));
        Assert.False(vm.HasSearch);
        Assert.False(vm.HasEmptyItems);
        Assert.Equal("Дисциплин: 2", vm.ItemsSummary);
    }

    [Fact]
    public async Task AddItem_WhileSearchHidesRows_UsesTotalPlanCountForIndex()
    {
        var api = Substitute.For<IApiClient>();
        api.GetDisciplinesAsync().Returns(new List<DisciplineDto>
        {
            new() { Id = 7, NameDiscipline = "История" }
        });
        var items = new[]
        {
            Item(1, 1, "ЕН.01", "Математика",
                new SemesterLoadDto { SemesterNumber = 1, Hours = 20 }),
            Item(2, 2, "ЕН.02", "Математический анализ",
                new SemesterLoadDto { SemesterNumber = 1, Hours = 30 }),
            Item(3, 3, "ОГСЭ.01", "История",
                new SemesterLoadDto { SemesterNumber = 1, Hours = 10 })
        };
        var vm = await NewViewModelAsync(api, items);
        await WaitUntilAsync(() => vm.Disciplines.Count == 1);

        vm.SearchText = "математ";
        Assert.Equal(2, vm.Items.Count);

        vm.AddItemCommand.Execute(null);

        // Индекс новой строки должен учитывать все строки плана, а не только видимые.
        Assert.Equal("4", vm.ItemIndex);
        Assert.NotNull(vm.ItemDiscipline);
        Assert.True(vm.IsItemEditorOpen);
    }

    private static CurriculumItemDto Item(
        int id,
        int index,
        string code,
        string name,
        SemesterLoadDto load) => new()
    {
        Id = id,
        Index = index,
        Code = code,
        DisciplineId = id,
        DisciplineName = name,
        SemesterLoads = new List<SemesterLoadDto> { load }
    };

    private static async Task<CurriculaViewModel> NewViewModelAsync(
        IApiClient api,
        IReadOnlyCollection<CurriculumItemDto> items)
    {
        api.GetCurriculaAsync().Returns(new List<CurriculumDto>());
        api.GetSpecializationsAsync().Returns(new List<SpecializationDto>());
        api.GetCurriculumAsync(Arg.Any<int>()).Returns(new CurriculumDetailDto
        {
            Id = 42,
            SpecializationName = "09.02.11",
            Year = 2026,
            Items = items.ToList()
        });

        var vm = new CurriculaViewModel(api)
        {
            SelectedCurriculum = new CurriculumDto
            {
                Id = 42,
                SpecializationName = "09.02.11",
                Year = 2026,
                ItemCount = items.Count
            }
        };

        await WaitUntilAsync(() => vm.CurrentDetail?.Id == 42);
        return vm;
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
