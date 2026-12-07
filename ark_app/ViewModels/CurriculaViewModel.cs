using System;
using System.Collections.ObjectModel;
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

    [ObservableProperty] private ObservableCollection<CurriculumDto> _curricula = new();
    [ObservableProperty] private ObservableCollection<SpecializationDto> _specializations = new();
    [ObservableProperty] private ObservableCollection<DisciplineDto> _disciplines = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedCurriculum))]
    private CurriculumDto? _selectedCurriculum;
    [ObservableProperty] private CurriculumDetailDto? _currentDetail;
    [ObservableProperty] private ObservableCollection<CurriculumItemDto> _items = new();
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedItem))]
    private CurriculumItemDto? _selectedItem;

    public bool HasCurrentDetail => CurrentDetail is not null;
    public bool HasNoCurrentDetail => CurrentDetail is null;
    public bool HasSelectedCurriculum => SelectedCurriculum is not null;
    public bool HasSelectedItem => SelectedItem is not null;

    partial void OnCurrentDetailChanged(CurriculumDetailDto? value)
    {
        OnPropertyChanged(nameof(HasCurrentDetail));
        OnPropertyChanged(nameof(HasNoCurrentDetail));
    }

    // Редактор плана
    [ObservableProperty] private bool _isPlanEditorOpen;
    [ObservableProperty] private int? _editingPlanId;
    [ObservableProperty] private string _planYear = DateTime.UtcNow.Year.ToString(CultureInfo.InvariantCulture);
    [ObservableProperty] private string _planName = string.Empty;
    [ObservableProperty] private SpecializationDto? _planSpecialization;

    // Редактор строки плана
    [ObservableProperty] private bool _isItemEditorOpen;
    [ObservableProperty] private int? _editingItemId;
    [ObservableProperty] private string _itemIndex = "1";
    [ObservableProperty] private DisciplineDto? _itemDiscipline;
    [ObservableProperty] private ObservableCollection<SemesterInput> _semesterInputs = new();

    public CurriculaViewModel(IApiClient api)
    {
        _api = api;
        _ = LoadAsync();
    }

    partial void OnSelectedCurriculumChanged(CurriculumDto? value)
    {
        if (value is null)
        {
            CurrentDetail = null;
            Items = new ObservableCollection<CurriculumItemDto>();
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
        Items = new ObservableCollection<CurriculumItemDto>(detail.Items.OrderBy(item => item.Index));
        SelectedItem = null;
    }

    private async Task ReloadWithSelectionAsync(int? selectedId)
    {
        await LoadAsync();
        if (selectedId.HasValue)
            SelectedCurriculum = Curricula.FirstOrDefault(c => c.Id == selectedId.Value);
    }

    // --- План ---

    [RelayCommand]
    private void AddPlan()
    {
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
        if (SelectedCurriculum is null)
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
        SelectedCurriculum = Curricula.FirstOrDefault(c =>
            c.SpecializationId == request.SpecializationId &&
            c.Year == request.Year &&
            (c.Name ?? string.Empty) == (request.Name ?? string.Empty));
    }

    [RelayCommand]
    private async Task DeletePlanAsync()
    {
        if (SelectedCurriculum is null)
            return;

        var curriculum = SelectedCurriculum;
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
        ItemIndex = (Items.Count + 1).ToString(CultureInfo.InvariantCulture);
        ItemDiscipline = Disciplines.FirstOrDefault();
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
            DisciplineId = ItemDiscipline.Id,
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
        if (SelectedItem is null || SelectedCurriculum is null)
            return;

        var item = SelectedItem;
        var planId = SelectedCurriculum.Id;
        var result = await _api.DeleteCurriculumItemAsync(item.Id);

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
