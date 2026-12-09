using ark_app.Models;
using ark_app.Services;
using ark_app.ViewModels;
using NSubstitute;
using System.Collections.ObjectModel;

namespace ARK_Tests;

public class CurriculaViewModelImportTests
{
    [Fact]
    public async Task ConfirmImport_SendsOnlyIncludedRows()
    {
        var api = Substitute.For<IApiClient>();
        CurriculumImportConfirmRequest? sent = null;

        api.ConfirmCurriculumImportAsync(Arg.Any<CurriculumImportConfirmRequest>())
            .Returns(call =>
            {
                sent = call.Arg<CurriculumImportConfirmRequest>();
                return ApiResult.Ok();
            });

        var vm = NewViewModel(api);
        var included = NewRow(isRecognized: true, rowNumber: 10, name: "История", hours: 40);
        var excluded = NewRow(isRecognized: false, rowNumber: 11, name: "Общие дисциплины", hours: 0);
        vm.ImportRows = new ObservableCollection<CurriculumImportRowEditor>
        {
            included,
            excluded
        };

        await vm.ConfirmImportCommand.ExecuteAsync(null);

        Assert.NotNull(sent);
        var item = Assert.Single(sent!.Items);
        Assert.Equal(10, item.RowNumber);
        Assert.Equal("История", item.Name);
        Assert.Single(item.SemesterLoads);
        Assert.Equal(40, item.SemesterLoads[0].Hours);
        Assert.False(vm.IsImportPreviewOpen);
    }

    [Fact]
    public async Task ConfirmImport_WithIncludedInvalidRow_ShowsErrorAndDoesNotCallApi()
    {
        var api = Substitute.For<IApiClient>();
        var vm = NewViewModel(api);
        var invalid = NewRow(isRecognized: false, rowNumber: 12, name: "Математика", hours: 0);
        invalid.Include = true;
        vm.ImportRows = new ObservableCollection<CurriculumImportRowEditor> { invalid };

        await vm.ConfirmImportCommand.ExecuteAsync(null);

        Assert.True(vm.HasError);
        Assert.Contains("Строка 12", vm.ErrorMessage);
        await api.DidNotReceive().ConfirmCurriculumImportAsync(
            Arg.Any<CurriculumImportConfirmRequest>());
    }

    [Fact]
    public void ExcludingRows_UpdatesImportSummary()
    {
        var vm = NewViewModel(Substitute.For<IApiClient>());
        var first = NewRow(isRecognized: true, rowNumber: 1, name: "История", hours: 40);
        var second = NewRow(isRecognized: true, rowNumber: 2, name: "Философия", hours: 20);
        vm.ImportRows = new ObservableCollection<CurriculumImportRowEditor> { first, second };

        Assert.Equal(2, vm.ImportIncludedCount);
        Assert.True(vm.CanConfirmImport);

        second.Include = false;

        Assert.Equal(1, vm.ImportIncludedCount);
        Assert.Equal(1, vm.ImportExcludedCount);
        Assert.Contains("1 из 2", vm.ImportSummary);
        Assert.True(vm.CanConfirmImport);
    }

    private static CurriculaViewModel NewViewModel(IApiClient api)
    {
        api.GetCurriculaAsync().Returns(new List<CurriculumDto>());
        api.GetSpecializationsAsync().Returns(new List<SpecializationDto>());
        api.GetDisciplinesAsync().Returns(new List<DisciplineDto>());
        api.GetCurriculumAsync(Arg.Any<int>()).Returns(new CurriculumDetailDto
        {
            Id = 42,
            SpecializationName = "09.02.11",
            Year = 2026
        });

        var vm = new CurriculaViewModel(api)
        {
            SelectedCurriculum = new CurriculumDto
            {
                Id = 42,
                SpecializationName = "09.02.11",
                Year = 2026,
                ItemCount = 0
            }
        };
        return vm;
    }

    private static CurriculumImportRowEditor NewRow(
        bool isRecognized,
        int rowNumber,
        string name,
        int hours) =>
        new(new CurriculumImportRowDto
        {
            RowNumber = rowNumber,
            Index = isRecognized ? "ОГСЭ.01" : "ОУД",
            Name = name,
            IsRecognized = isRecognized,
            Message = isRecognized ? null : "Индекс не распознан",
            SemesterHours = hours > 0
                ? new List<SemesterLoadDto> { new() { SemesterNumber = 1, Hours = hours } }
                : new List<SemesterLoadDto>()
        });
}
