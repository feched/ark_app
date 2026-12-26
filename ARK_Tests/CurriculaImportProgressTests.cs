using System.Collections.ObjectModel;
using ark_app.Models;
using ark_app.Services;
using ark_app.ViewModels;
using NSubstitute;

namespace ARK_Tests;

public class CurriculaImportProgressTests
{
    [Fact]
    public async Task ImportPreview_ShowsStagesProgressAndBlocksReentry()
    {
        var api = Substitute.For<IApiClient>();
        var releasePreview = new TaskCompletionSource<CurriculumImportPreviewResult>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var apiCalls = 0;

        api.ImportCurriculumPreviewAsync(Arg.Any<int>(), Arg.Any<string>(), Arg.Any<byte[]>())
            .Returns(_ =>
            {
                Interlocked.Increment(ref apiCalls);
                return releasePreview.Task;
            });
        ConfigureCommonApi(api);

        var vm = NewViewModel(api);
        var stages = new List<string>();
        var progressValues = new List<double>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CurriculaViewModel.ImportProgressStage))
                stages.Add(vm.ImportProgressStage);
            if (e.PropertyName == nameof(CurriculaViewModel.ImportProgress))
                progressValues.Add(vm.ImportProgress);
        };

        // Готовим 45 строк, чтобы цикл проверки успел несколько раз обновить прогресс.
        var rows = Enumerable.Range(1, 45)
            .Select(number => new CurriculumImportRowDto
            {
                RowNumber = number,
                Index = $"ЕН.{number:00}",
                Name = $"Дисциплина {number}",
                IsRecognized = true,
                SemesterHours = new List<SemesterLoadDto>
                {
                    new() { SemesterNumber = 1, Hours = 10 }
                }
            })
            .ToList();
        var preview = new CurriculumImportPreviewDto
        {
            FileName = "plan.xlsx",
            SheetName = "План",
            Rows = rows,
            TotalHours = 450
        };

        var readStarted = false;
        var importTask = vm.ImportFromExcelAsync("plan.xlsx", () =>
        {
            readStarted = true;
            return Task.FromResult(new byte[] { 1, 2, 3 });
        });

        await WaitUntilAsync(() => apiCalls == 1);
        Assert.True(readStarted);
        Assert.True(vm.IsImporting);
        Assert.False(vm.CanStartImport);
        Assert.False(vm.CanCancelImport);
        Assert.Contains("Чтение файла Excel", stages.First());
        Assert.Contains("Разбор файла Excel", vm.ImportProgressStage);
        Assert.True(vm.IsImportProgressIndeterminate);
        Assert.Equal("", vm.ImportProgressPercentText);
        Assert.False(vm.HasImportProgressPercent);

        // Повторный запуск во время импорта игнорируется и не вызывает API второй раз.
        var duplicateTask = vm.ImportFromExcelAsync("plan.xlsx", () => Task.FromResult(new byte[] { 9 }));
        await duplicateTask;
        Assert.Equal(1, apiCalls);

        releasePreview.SetResult(CurriculumImportPreviewResult.Ok(preview));
        await importTask;

        Assert.False(vm.IsImporting);
        Assert.True(vm.CanStartImport);
        Assert.True(vm.CanCancelImport);
        Assert.True(vm.IsImportPreviewOpen);
        Assert.Equal(45, vm.ImportRows.Count);
        Assert.Equal("plan.xlsx", vm.ImportFileName);
        Assert.Equal(100, vm.ImportProgress);
        Assert.False(vm.IsImportProgressIndeterminate);
        Assert.Equal("100%", vm.ImportProgressPercentText);
        Assert.True(vm.HasImportProgressPercent);
        Assert.Contains(stages, stage => stage.Contains("Проверка строк: 20 из 45"));
        Assert.Contains(stages, stage => stage.Contains("Проверка строк: 40 из 45"));
        Assert.Contains(stages, stage => stage.Contains("Готово"));

        // Прогресс этапа проверки растёт монотонно после скачка к 30%.
        var checkProgress = progressValues.Where(value => value >= 30 && value < 100).ToList();
        Assert.NotEmpty(checkProgress);
        for (var i = 1; i < checkProgress.Count; i++)
            Assert.True(checkProgress[i] >= checkProgress[i - 1]);
    }

    [Fact]
    public async Task ImportPreview_Error_ResetsBusyAndShowsMessage()
    {
        var api = Substitute.For<IApiClient>();
        api.ImportCurriculumPreviewAsync(Arg.Any<int>(), Arg.Any<string>(), Arg.Any<byte[]>())
            .Returns(CurriculumImportPreviewResult.Fail("Не удалось разобрать файл Excel"));
        ConfigureCommonApi(api);

        var vm = NewViewModel(api);
        await vm.ImportFromExcelAsync("broken.xlsx", new byte[] { 1, 2, 3 });

        Assert.False(vm.IsImporting);
        Assert.True(vm.HasError);
        Assert.Contains("Не удалось разобрать", vm.ErrorMessage);
        Assert.False(vm.IsImportPreviewOpen);
        Assert.True(vm.CanStartImport);
    }

    [Fact]
    public async Task ImportPreview_EmptyFile_DoesNotCallApi()
    {
        var api = Substitute.For<IApiClient>();
        ConfigureCommonApi(api);
        var vm = NewViewModel(api);

        await vm.ImportFromExcelAsync("empty.xlsx", Array.Empty<byte>());

        Assert.False(vm.IsImporting);
        Assert.True(vm.HasError);
        Assert.Contains("Файл пуст", vm.ErrorMessage);
        await api.DidNotReceive().ImportCurriculumPreviewAsync(
            Arg.Any<int>(), Arg.Any<string>(), Arg.Any<byte[]>());
    }

    [Fact]
    public async Task ConfirmImport_ShowsSavingStage_BlocksRepeatAndClosesPreview()
    {
        var api = Substitute.For<IApiClient>();
        var releaseConfirm = new TaskCompletionSource<ApiResult>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var confirmCalls = 0;

        api.ConfirmCurriculumImportAsync(Arg.Any<CurriculumImportConfirmRequest>())
            .Returns(_ =>
            {
                Interlocked.Increment(ref confirmCalls);
                return releaseConfirm.Task;
            });
        ConfigureCommonApi(api);

        var vm = NewViewModel(api);
        var row = new CurriculumImportRowEditor(new CurriculumImportRowDto
        {
            RowNumber = 5,
            Index = "ОГСЭ.01",
            Name = "История",
            IsRecognized = true,
            SemesterHours = new List<SemesterLoadDto>
            {
                new() { SemesterNumber = 1, Hours = 40 }
            }
        });
        vm.ImportRows = new ObservableCollection<CurriculumImportRowEditor> { row };
        vm.IsImportPreviewOpen = true;

        var confirmTask = vm.ConfirmImportCommand.ExecuteAsync(null);
        await WaitUntilAsync(() => confirmCalls == 1);

        Assert.True(vm.IsImporting);
        Assert.False(vm.CanConfirmImport);
        Assert.False(vm.CanStartImport);
        Assert.False(vm.CanCancelImport);
        Assert.Contains("Сохранение плана в базу данных", vm.ImportProgressStage);
        Assert.True(vm.IsImportProgressIndeterminate);

        // Повторное нажатие во время сохранения не отправляет запрос второй раз.
        await vm.ConfirmImportCommand.ExecuteAsync(null);
        Assert.Equal(1, confirmCalls);

        releaseConfirm.SetResult(ApiResult.Ok());
        await confirmTask;

        Assert.False(vm.IsImporting);
        Assert.False(vm.IsImportPreviewOpen);
        Assert.Equal(100, vm.ImportProgress);
        Assert.Contains("Готово", vm.ImportProgressStage);
        Assert.True(vm.CanStartImport);
    }

    [Fact]
    public async Task ConfirmImport_Error_KeepsPreviewOpenAndShowsError()
    {
        var api = Substitute.For<IApiClient>();
        api.ConfirmCurriculumImportAsync(Arg.Any<CurriculumImportConfirmRequest>())
            .Returns(ApiResult.Fail("Строка 5: индекс встречается дважды"));
        ConfigureCommonApi(api);

        var vm = NewViewModel(api);
        var row = new CurriculumImportRowEditor(new CurriculumImportRowDto
        {
            RowNumber = 5,
            Index = "ОГСЭ.01",
            Name = "История",
            IsRecognized = true,
            SemesterHours = new List<SemesterLoadDto>
            {
                new() { SemesterNumber = 1, Hours = 40 }
            }
        });
        vm.ImportRows = new ObservableCollection<CurriculumImportRowEditor> { row };
        vm.IsImportPreviewOpen = true;

        await vm.ConfirmImportCommand.ExecuteAsync(null);

        Assert.False(vm.IsImporting);
        Assert.True(vm.IsImportPreviewOpen);
        Assert.True(vm.HasError);
        Assert.Contains("дважды", vm.ErrorMessage);
        Assert.True(vm.CanConfirmImport);
    }

    private static void ConfigureCommonApi(IApiClient api)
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
    }

    private static CurriculaViewModel NewViewModel(IApiClient api) =>
        new CurriculaViewModel(api)
        {
            SelectedCurriculum = new CurriculumDto
            {
                Id = 42,
                SpecializationName = "09.02.11",
                Year = 2026,
                ItemCount = 0
            }
        };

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
}
