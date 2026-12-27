using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using ark_app.Models;
using ark_app.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ark_app.ViewModels;

/// <summary>Учебные планы: заголовок, строки дисциплин и часы по семестрам.</summary>
public partial class CurriculaViewModel : AdminPageViewModelBase
{
    private readonly IApiClient _api;
    private List<CurriculumItemDto> _allItems = new();

    [ObservableProperty] private ObservableCollection<CurriculumDto> _curricula = new();
    [ObservableProperty] private ObservableCollection<CurriculumDto> _selectedCurricula = new();
    [ObservableProperty] private ObservableCollection<SpecializationDto> _specializations = new();
    [ObservableProperty] private ObservableCollection<DisciplineDto> _disciplines = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedCurriculum))]
    private CurriculumDto? _selectedCurriculum;
    [ObservableProperty] private CurriculumDetailDto? _currentDetail;
    [ObservableProperty] private ObservableCollection<CurriculumItemDto> _items = new();
    [ObservableProperty] private ObservableCollection<CurriculumItemDto> _selectedPlanItems = new();
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedItem))]
    private CurriculumItemDto? _selectedItem;
    [ObservableProperty] private string _searchText = string.Empty;

    public bool HasCurrentDetail => CurrentDetail is not null;
    public bool HasNoCurrentDetail => CurrentDetail is null;
    public bool HasSelectedCurriculum => SelectedCurriculum is not null;
    public bool HasSelectedItem => SelectedItem is not null;
    public bool HasSelectedCurricula => SelectedCurricula.Count > 0;
    public bool HasSelectedPlanItems => SelectedPlanItems.Count > 0;
    public bool HasSearch => !string.IsNullOrWhiteSpace(SearchText);
    public bool HasEmptyItems => Items.Count == 0;
    public string EmptyItemsMessage => HasSearch
        ? "По запросу ничего не найдено. Измените или очистите поиск."
        : "В учебном плане пока нет дисциплин.";
    public string ItemsSummary => HasSearch
        ? $"Найдено: {Items.Count} из {_allItems.Count}"
        : $"Дисциплин: {_allItems.Count}";

    /// <summary>Поиск можно очистить кнопкой рядом со строкой поиска.</summary>
    [RelayCommand]
    private void ClearSearch() => SearchText = string.Empty;

    partial void OnCurrentDetailChanged(CurriculumDetailDto? value)
    {
        OnPropertyChanged(nameof(HasCurrentDetail));
        OnPropertyChanged(nameof(HasNoCurrentDetail));
    }

    partial void OnSearchTextChanged(string value) => ApplyItemFilter();

    // Редактор плана
    [ObservableProperty] private bool _isPlanEditorOpen;
    [ObservableProperty] private bool _isSavingPlan;
    [ObservableProperty] private int? _editingPlanId;
    [ObservableProperty] private string _planYear = DateTime.UtcNow.Year.ToString(CultureInfo.InvariantCulture);
    [ObservableProperty] private string _planName = string.Empty;
    [ObservableProperty] private SpecializationDto? _planSpecialization;

    // Редактор строки плана
    [ObservableProperty] private bool _isItemEditorOpen;
    [ObservableProperty] private int? _editingItemId;
    [ObservableProperty] private string _itemIndex = "1";
    [ObservableProperty] private DisciplineDto? _itemDiscipline;
    [ObservableProperty] private bool _itemIsSubgrouped;
    [ObservableProperty] private ObservableCollection<SemesterInput> _semesterInputs = new();

    // Импорт из Excel (M9)
    [ObservableProperty] private bool _isImportPreviewOpen;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConfirmImport))]
    [NotifyPropertyChangedFor(nameof(CanStartImport))]
    [NotifyPropertyChangedFor(nameof(CanCancelImport))]
    private bool _isImporting;
    [ObservableProperty] private double _importProgress;
    [ObservableProperty] private string _importProgressStage = string.Empty;
    [ObservableProperty] private bool _isImportProgressIndeterminate;
    [ObservableProperty] private string _importFileName = string.Empty;
    [ObservableProperty] private string _importSheetName = string.Empty;
    [ObservableProperty] private ObservableCollection<CurriculumImportRowEditor> _importRows = new();
    [ObservableProperty] private ObservableCollection<string> _importWarnings = new();
    [ObservableProperty] private bool _replaceExistingOnImport = true;
    [ObservableProperty] private int _importTotalHours;
    [ObservableProperty] private int _importSemesterTotal;
    [ObservableProperty] private int _importRowTotalLoad;

    public bool HasImportRows => ImportRows.Count > 0;
    public bool HasImportWarnings => ImportWarnings.Count > 0;
    public string ImportSheetCaption =>
        string.IsNullOrWhiteSpace(ImportSheetName) ? string.Empty : $"Лист: {ImportSheetName}";
    public int ImportIncludedCount => ImportRows.Count(row => row.Include);
    public int ImportExcludedCount => ImportRows.Count(row => !row.Include);
    public int ImportInvalidCount => ImportRows.Count(row => !row.IsValid);
    public bool HasImportInvalidRows => ImportInvalidCount > 0;
    public bool CanConfirmImport =>
        ImportIncludedCount > 0 && !HasImportInvalidRows && !IsImporting;
    public bool CanStartImport => HasSelectedCurriculum && !IsImporting;
    public bool CanCancelImport => !IsImporting;
    public bool HasImportProgressPercent => !IsImportProgressIndeterminate && ImportProgress > 0;
    public string ImportProgressPercentText =>
        IsImportProgressIndeterminate ? string.Empty : $"{Math.Round(ImportProgress):0}%";
    public string ImportSummary =>
        $"К сохранению: {ImportIncludedCount} из {ImportRows.Count}" +
        (ImportExcludedCount > 0 ? $" · исключено: {ImportExcludedCount}" : string.Empty);
    public string ImportTotalCaption =>
        $"Итого в Excel: {ImportTotalHours} ч. · по семестрам: {ImportSemesterTotal} ч. · " +
        $"по колонке F: {ImportRowTotalLoad} ч.";
    public bool HasImportTotal => ImportTotalHours > 0;
    public string ImportHint => HasImportInvalidRows
        ? "У включённых строк заполните наименование и часы или снимите «Включить»."
        : "Индекс, наименование и часы можно править двойным кликом по ячейке. Разделы и итоговые строки снимите галочкой «Включить».";

    partial void OnImportRowsChanged(ObservableCollection<CurriculumImportRowEditor> value)
    {
        foreach (var row in value)
            row.PropertyChanged += OnImportRowChanged;

        NotifyImportSummary();
    }

    private void OnImportRowChanged(object? sender, PropertyChangedEventArgs e) =>
        NotifyImportSummary();

    private void NotifyImportSummary()
    {
        OnPropertyChanged(nameof(HasImportRows));
        OnPropertyChanged(nameof(ImportIncludedCount));
        OnPropertyChanged(nameof(ImportExcludedCount));
        OnPropertyChanged(nameof(ImportInvalidCount));
        OnPropertyChanged(nameof(HasImportInvalidRows));
        OnPropertyChanged(nameof(ImportSummary));
        OnPropertyChanged(nameof(ImportHint));
        OnPropertyChanged(nameof(CanConfirmImport));
    }

    partial void OnImportWarningsChanged(ObservableCollection<string> value) =>
        OnPropertyChanged(nameof(HasImportWarnings));

    partial void OnImportTotalHoursChanged(int value) =>
        OnPropertyChanged(nameof(ImportTotalCaption));

    partial void OnImportSemesterTotalChanged(int value) =>
        OnPropertyChanged(nameof(ImportTotalCaption));

    partial void OnImportRowTotalLoadChanged(int value) =>
        OnPropertyChanged(nameof(ImportTotalCaption));

    partial void OnImportSheetNameChanged(string value) =>
        OnPropertyChanged(nameof(ImportSheetCaption));

    partial void OnImportProgressChanged(double value)
    {
        OnPropertyChanged(nameof(HasImportProgressPercent));
        OnPropertyChanged(nameof(ImportProgressPercentText));
    }

    partial void OnIsImportProgressIndeterminateChanged(bool value)
    {
        OnPropertyChanged(nameof(HasImportProgressPercent));
        OnPropertyChanged(nameof(ImportProgressPercentText));
    }

    partial void OnIsImportingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanConfirmImport));
        OnPropertyChanged(nameof(CanStartImport));
        OnPropertyChanged(nameof(CanCancelImport));
    }

    /// <summary>
    /// Обновляет состояние индикатора импорта для отображения в оверлее.
    /// Значение прогресса — от 0 до 100; при indeterminate шкала анимируется.
    /// </summary>
    private void SetImportStage(string stage, double progress, bool indeterminate = false)
    {
        ImportProgressStage = stage;
        IsImportProgressIndeterminate = indeterminate;
        ImportProgress = Math.Clamp(progress, 0, 100);
    }

    public CurriculaViewModel(IApiClient api)
    {
        _api = api;
        SelectedCurricula.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasSelectedCurricula));
        SelectedPlanItems.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasSelectedPlanItems));
        _ = LoadAsync();
    }

    partial void OnSelectedCurriculumChanged(CurriculumDto? value)
    {
        if (value is null)
        {
            CurrentDetail = null;
            _allItems = new List<CurriculumItemDto>();
            Items = new ObservableCollection<CurriculumItemDto>();
            SelectedItem = null;
            SelectedPlanItems.Clear();
            NotifyItemsState();
            return;
        }

        _ = LoadDetailAsync(value.Id);
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true;
        try
        {
            var curricula = await _api.GetCurriculaAsync() ?? new();
            var specializations = await _api.GetSpecializationsAsync() ?? new();
            var disciplines = await _api.GetDisciplinesAsync() ?? new();

            Curricula.Clear();
            foreach (var curriculum in curricula)
                Curricula.Add(curriculum);

            Specializations.Clear();
            foreach (var specialization in specializations)
                Specializations.Add(specialization);

            Disciplines.Clear();
            foreach (var discipline in disciplines)
                Disciplines.Add(discipline);

            SelectedCurriculum = null;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadDetailAsync(int id)
    {
        var detail = await _api.GetCurriculumAsync(id);
        if (detail is null)
        {
            ErrorMessage = "Не удалось загрузить учебный план";
            return;
        }

        CurrentDetail = detail;
        _allItems = detail.Items.OrderBy(item => item.Index).ToList();
        SelectedItem = null;
        SelectedPlanItems.Clear();
        ApplyItemFilter();
    }

    /// <summary>
    /// Фильтрует полный список дисциплин плана по поисковой строке.
    /// Выбор сохраняется только для строк, оставшихся в отфильтрованном списке.
    /// </summary>
    private void ApplyItemFilter()
    {
        var filtered = string.IsNullOrWhiteSpace(SearchText)
            ? _allItems
            : _allItems
                .Where(item => MatchesItem(item, SearchText))
                .ToList();

        var selectedItemId = SelectedItem?.Id;
        var selectedIds = SelectedPlanItems.Select(item => item.Id).ToHashSet();

        Items = new ObservableCollection<CurriculumItemDto>(filtered);
        SelectedItem = selectedItemId.HasValue
            ? Items.FirstOrDefault(item => item.Id == selectedItemId.Value)
            : null;

        var keptSelection = Items.Where(item => selectedIds.Contains(item.Id)).ToList();
        SelectedPlanItems.Clear();
        foreach (var item in keptSelection)
            SelectedPlanItems.Add(item);

        NotifyItemsState();
    }

    /// <summary>
    /// Проверяет совпадение запроса с индексом, названием, аттестацией и часами.
    /// Дополнительно приравнивает «ё» к «е», чтобы «зачет» находил «Зачёт»:
    /// базовая нормализация SearchText пунктуацию и регистр уже учитывает,
    /// а букву «ё» заменяем здесь, не меняя общий сервис.
    /// </summary>
    private static bool MatchesItem(CurriculumItemDto item, string query)
    {
        if (ark_app.Services.SearchText.Matches(
                query,
                item.DisciplineName,
                item.Code,
                item.DisplayIndex,
                item.AttestationSummary,
                item.LoadsSummary,
                item.TotalSummary))
            return true;

        return ark_app.Services.SearchText.Matches(
            FoldYo(query),
            FoldYo(item.DisciplineName),
            FoldYo(item.Code),
            FoldYo(item.DisplayIndex),
            FoldYo(item.AttestationSummary),
            FoldYo(item.LoadsSummary),
            FoldYo(item.TotalSummary));
    }

    private static string FoldYo(string? value) =>
        (value ?? string.Empty).Replace('ё', 'е').Replace('Ё', 'Е');

    private void NotifyItemsState()
    {
        OnPropertyChanged(nameof(HasSearch));
        OnPropertyChanged(nameof(HasEmptyItems));
        OnPropertyChanged(nameof(EmptyItemsMessage));
        OnPropertyChanged(nameof(ItemsSummary));
    }

    private async Task ReloadWithSelectionAsync(int? selectedId)
    {
        var previous = SelectedCurriculum;
        await LoadAsync();
        if (selectedId.HasValue)
        {
            // Если после перезагрузки список ещё не вернул план (например,
            // ответ пришёл пустым или задержался), сохраняем прежний выбор,
            // чтобы экран не терял активный учебный план.
            SelectedCurriculum = Curricula.FirstOrDefault(c => c.Id == selectedId.Value)
                                ?? (previous?.Id == selectedId.Value ? previous : null);
        }
    }

    // --- Импорт из Excel ---

    /// <summary>
    /// Загружает .xlsx в API и открывает предпросмотр. Сохранение выполняется отдельно,
    /// после подтверждения администратором. Пока идёт работа, на экране показывается
    /// индикатор этапов (чтение файла, разбор Excel, проверка строк).
    /// </summary>
    public Task ImportFromExcelAsync(string fileName, byte[] fileBytes) =>
        ImportFromExcelAsync(fileName, () => Task.FromResult(fileBytes));

    /// <summary>
    /// Значение байтов файла читается переданным делегатом, чтобы этап чтения файла
    /// тоже отображался в индикаторе прогресса.
    /// </summary>
    public async Task ImportFromExcelAsync(string fileName, Func<Task<byte[]>> readFileBytes)
    {
        // Повторный запуск во время уже идущего импорта не допускаем.
        if (IsImporting)
            return;

        ErrorMessage = null;

        if (SelectedCurriculum is null)
        {
            ErrorMessage = "Сначала выберите учебный план для импорта";
            return;
        }

        IsImporting = true;
        try
        {
            SetImportStage("Этап 1 из 4 · Чтение файла Excel", 5, indeterminate: true);
            var fileBytes = await readFileBytes();
            if (fileBytes.Length == 0)
            {
                ErrorMessage = "Файл пуст. Выберите другой файл Excel";
                return;
            }

            SetImportStage("Этап 2 из 4 · Разбор файла Excel и чтение строк", 25, indeterminate: true);
            var result = await _api.ImportCurriculumPreviewAsync(
                SelectedCurriculum.Id,
                fileName,
                fileBytes);

            if (!result.Success || result.Preview is null)
            {
                ErrorMessage = result.Error ?? "Не удалось разобрать файл Excel";
                return;
            }

            SetImportStage("Этап 3 из 4 · Проверка строк: 0 из " + result.Preview.Rows.Count, 30);
            var orderedRows = result.Preview.Rows
                .OrderBy(row => row.RowNumber)
                .ToList();
            var editors = new List<CurriculumImportRowEditor>(orderedRows.Count);

            // Тяжёлый для больших планов цикл проверки отдаёт управление UI-потоку,
            // чтобы прогресс-бар и текст этапа обновлялись без подвисания окна.
            for (var i = 0; i < orderedRows.Count; i++)
            {
                editors.Add(new CurriculumImportRowEditor(orderedRows[i]));

                if ((i + 1) % 20 == 0 || i == orderedRows.Count - 1)
                {
                    var percent = orderedRows.Count == 0
                        ? 90d
                        : 30 + 60d * (i + 1) / orderedRows.Count;
                    SetImportStage(
                        $"Этап 3 из 4 · Проверка строк: {i + 1} из {orderedRows.Count}",
                        percent);
                    await Task.Yield();
                }
            }

            ImportFileName = result.Preview.FileName;
            ImportSheetName = result.Preview.SheetName;
            ImportRows = new ObservableCollection<CurriculumImportRowEditor>(editors);
            ImportWarnings = new ObservableCollection<string>(result.Preview.Warnings);
            ImportTotalHours = result.Preview.TotalHours;
            ImportSemesterTotal = result.Preview.SemesterTotal;
            ImportRowTotalLoad = result.Preview.RowTotalLoad;
            ReplaceExistingOnImport = SelectedCurriculum.ItemCount > 0;

            SetImportStage("Готово · Предпросмотр импорта готов", 100);
            await Task.Yield();
            IsImportPreviewOpen = true;
        }
        finally
        {
            IsImporting = false;
        }
    }

    [RelayCommand]
    private void CancelImport()
    {
        IsImportPreviewOpen = false;
        ErrorMessage = null;
    }

    [RelayCommand]
    private async Task ConfirmImportAsync()
    {
        // Защита от повторного запуска сохранения (кнопка или клавиатура).
        if (IsImporting)
            return;

        if (SelectedCurriculum is null)
        {
            ErrorMessage = "Сначала выберите учебный план для импорта";
            return;
        }

        var included = ImportRows.Where(row => row.Include).ToList();
        if (included.Count == 0)
        {
            ErrorMessage = "В файле нет строк, отмеченных для сохранения";
            return;
        }

        var invalid = included.FirstOrDefault(row => !row.IsValid);
        if (invalid is not null)
        {
            ErrorMessage = invalid.HasName
                ? $"Строка {invalid.RowNumber}: укажите часы хотя бы за один семестр"
                : $"Строка {invalid.RowNumber}: укажите наименование дисциплины";
            return;
        }

        var request = new CurriculumImportConfirmRequest
        {
            CurriculumId = SelectedCurriculum.Id,
            ReplaceExisting = ReplaceExistingOnImport,
            TotalLoad = ImportTotalHours > 0
                ? ImportTotalHours
                : included.Sum(row => row.TotalHours),
            Items = included.Select(row => row.ToConfirmItem()).ToList()
        };

        IsImporting = true;
        try
        {
            SetImportStage("Этап 4 из 4 · Сохранение плана в базу данных", 20, indeterminate: true);
            var result = await _api.ConfirmCurriculumImportAsync(request);
            if (!result.Success)
            {
                ErrorMessage = result.Error;
                return;
            }

            SetImportStage("Загрузка сохранённого учебного плана", 80, indeterminate: true);
            var planId = SelectedCurriculum.Id;
            IsImportPreviewOpen = false;
            ErrorMessage = null;
            await ReloadWithSelectionAsync(planId);

            SetImportStage("Готово · Учебный план сохранён", 100);
        }
        finally
        {
            IsImporting = false;
        }
    }

    // --- План ---

    [RelayCommand]
    private void AddPlan()
    {
        // Повторное нажатие «Добавить» не должно заново перезаполнять уже открытую форму:
        // иначе введённые значения сбрасываются и кажется, что окно заполняется дважды.
        if (IsPlanEditorOpen && !EditingPlanId.HasValue && !IsSavingPlan)
            return;
        if (IsSavingPlan)
            return;

        ErrorMessage = null;
        EditingPlanId = null;
        PlanName = string.Empty;
        PlanYear = DateTime.UtcNow.Year.ToString(CultureInfo.InvariantCulture);
        PlanSpecialization = Specializations.FirstOrDefault();
        IsPlanEditorOpen = true;
    }

    [RelayCommand]
    private void EditPlan()
    {
        if (SelectedCurriculum is null || IsSavingPlan)
            return;

        ErrorMessage = null;
        EditingPlanId = SelectedCurriculum.Id;
        PlanName = SelectedCurriculum.Name ?? string.Empty;
        PlanYear = SelectedCurriculum.Year.ToString(CultureInfo.InvariantCulture);
        PlanSpecialization = Specializations.FirstOrDefault(s => s.Id == SelectedCurriculum.SpecializationId);
        IsPlanEditorOpen = true;
    }

    [RelayCommand]
    private void CancelPlan() => IsPlanEditorOpen = false;

    [RelayCommand]
    private async Task SavePlanAsync()
    {
        // Защита от повторного нажатия «Сохранить» (двойной клик, Enter): запрос уходит один раз.
        if (IsSavingPlan)
            return;

        if (PlanSpecialization is null)
        {
            ErrorMessage = "Выберите специальность";
            return;
        }
        if (!int.TryParse(PlanYear, NumberStyles.Integer, CultureInfo.InvariantCulture, out var year))
        {
            ErrorMessage = "Год должен быть числом";
            return;
        }

        var request = new CurriculumRequest
        {
            SpecializationId = PlanSpecialization.Id,
            Year = year,
            Name = string.IsNullOrWhiteSpace(PlanName) ? null : PlanName.Trim()
        };

        var editingId = EditingPlanId;
        IsSavingPlan = true;
        try
        {
            var result = editingId.HasValue
                ? await _api.UpdateCurriculumAsync(editingId.Value, request)
                : await _api.CreateCurriculumAsync(request);

            if (!result.Success)
            {
                ErrorMessage = result.Error;
                return;
            }

            IsPlanEditorOpen = false;

            if (editingId.HasValue)
            {
                await ReloadWithSelectionAsync(editingId);
                return;
            }

            await LoadAsync();
            SelectedCurriculum = Curricula
                .Where(c => c.SpecializationId == request.SpecializationId &&
                            c.Year == request.Year)
                .OrderByDescending(c => c.Id)
                .FirstOrDefault();
        }
        finally
        {
            IsSavingPlan = false;
        }
    }

    [RelayCommand]
    private async Task DeletePlanAsync()
    {
        var targets = SelectedCurricula.Count > 0
            ? SelectedCurricula.ToList()
            : SelectedCurriculum is null
                ? new List<CurriculumDto>()
                : new List<CurriculumDto> { SelectedCurriculum };

        if (targets.Count == 0)
            return;

        if (targets.Count > 1)
        {
            await RequestDeleteManyAsync(
                "Учебные планы",
                targets.Select(curriculum => curriculum.DisplayName).ToList(),
                async () =>
                {
                    CurrentDetail = null;
                    Items = new ObservableCollection<CurriculumItemDto>();
                    return await DeleteManyAsync(
                        targets.Select(curriculum => (curriculum.Id, curriculum.DisplayName)).ToList(),
                        id => _api.DeleteAsync("curricula", id, cascade: true),
                        LoadAsync);
                });
            return;
        }

        var curriculum = targets[0];
        await RequestDeleteAsync(
            "Учебный план",
            curriculum.DisplayName,
            () => _api.GetDependenciesAsync("curricula", curriculum.Id),
            async () =>
            {
                var result = await _api.DeleteAsync("curricula", curriculum.Id, cascade: true);
                if (result.Success)
                {
                    CurrentDetail = null;
                    Items = new ObservableCollection<CurriculumItemDto>();
                    await LoadAsync();
                }
                return result.Success;
            });
    }

    // --- Строки плана ---

    [RelayCommand]
    private void AddItem()
    {
        if (SelectedCurriculum is null)
        {
            ErrorMessage = "Сначала выберите учебный план";
            return;
        }

        ErrorMessage = null;
        EditingItemId = null;
        // Номер считается по всем строкам плана, а не по отфильтрованному списку,
        // иначе при активном поиске предлагался бы уже занятый индекс.
        ItemIndex = (_allItems.Count + 1).ToString(CultureInfo.InvariantCulture);
        ItemDiscipline = Disciplines.FirstOrDefault();
        ItemIsSubgrouped = false;
        SemesterInputs = BuildSemesterInputs(null);
        IsItemEditorOpen = true;
    }

    [RelayCommand]
    private void EditItem()
    {
        if (SelectedItem is null)
            return;

        ErrorMessage = null;
        EditingItemId = SelectedItem.Id;
        ItemIndex = SelectedItem.Index.ToString(CultureInfo.InvariantCulture);
        ItemDiscipline = Disciplines.FirstOrDefault(d => d.Id == SelectedItem.DisciplineId);
        ItemIsSubgrouped = SelectedItem.IsSubgrouped;
        SemesterInputs = BuildSemesterInputs(SelectedItem);
        IsItemEditorOpen = true;
    }

    [RelayCommand]
    private void CancelItem() => IsItemEditorOpen = false;

    [RelayCommand]
    private async Task SaveItemAsync()
    {
        if (SelectedCurriculum is null || ItemDiscipline is null)
        {
            ErrorMessage = "Выберите дисциплину";
            return;
        }
        if (!int.TryParse(ItemIndex, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) || index <= 0)
        {
            ErrorMessage = "Порядковый номер должен быть положительным числом";
            return;
        }

        var loads = SemesterInputs
            .Select(input => new SemesterLoadRequest
            {
                SemesterNumber = input.SemesterNumber,
                Hours = int.TryParse(input.Hours, NumberStyles.Integer, CultureInfo.InvariantCulture, out var hours)
                    ? hours
                    : 0
            })
            .Where(load => load.Hours > 0)
            .ToList();

        var request = new CurriculumItemRequest
        {
            Index = index,
            Code = EditingItemId.HasValue ? SelectedItem?.Code : null,
            DisciplineId = ItemDiscipline.Id,
            IsSubgrouped = ItemIsSubgrouped,
            SemesterLoads = loads
        };

        var result = EditingItemId.HasValue
            ? await _api.UpdateCurriculumItemAsync(EditingItemId.Value, request)
            : await _api.AddCurriculumItemAsync(SelectedCurriculum.Id, request);

        if (!result.Success)
        {
            ErrorMessage = result.Error;
            return;
        }

        IsItemEditorOpen = false;
        var planId = SelectedCurriculum.Id;
        await ReloadWithSelectionAsync(planId);
    }

    [RelayCommand]
    private async Task DeleteItemAsync()
    {
        if (SelectedCurriculum is null)
            return;

        var targets = SelectedPlanItems.Count > 0
            ? SelectedPlanItems.ToList()
            : SelectedItem is null
                ? new List<CurriculumItemDto>()
                : new List<CurriculumItemDto> { SelectedItem };

        if (targets.Count == 0)
            return;

        var planId = SelectedCurriculum.Id;

        if (targets.Count > 1)
        {
            await RequestDeleteManyAsync(
                "Дисциплины плана",
                targets.Select(item => $"{item.DisplayIndex} {item.DisciplineName}").ToList(),
                () => DeleteManyAsync(
                    targets.Select(item => (item.Id, item.DisciplineName)).ToList(),
                    id => _api.DeleteCurriculumItemAsync(id),
                    () => ReloadWithSelectionAsync(planId)));
            return;
        }

        var itemToDelete = targets[0];
        var result = await _api.DeleteCurriculumItemAsync(itemToDelete.Id);

        if (!result.Success)
        {
            ErrorMessage = result.Error;
            return;
        }

        await ReloadWithSelectionAsync(planId);
    }

    private static ObservableCollection<SemesterInput> BuildSemesterInputs(CurriculumItemDto? item)
    {
        var inputs = new ObservableCollection<SemesterInput>();
        for (var semester = 1; semester <= 8; semester++)
        {
            var hours = item?.SemesterLoads
                .FirstOrDefault(load => load.SemesterNumber == semester)?.Hours ?? 0;

            inputs.Add(new SemesterInput
            {
                SemesterNumber = semester,
                Hours = hours.ToString(CultureInfo.InvariantCulture)
            });
        }

        return inputs;
    }
}
