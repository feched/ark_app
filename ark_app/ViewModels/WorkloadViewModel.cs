using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using ark_app.Models;
using ark_app.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ark_app.ViewModels;

/// <summary>
/// Отдельная страница «Нагрузка»: закрепление дисциплин учебного плана
/// за преподавателями. Вынесена из вкладок учебного процесса в собственный
/// пункт бокового меню.
/// </summary>
public partial class WorkloadViewModel : AdminPageViewModelBase
{
    private readonly IApiClient _api;
    private bool _syncingDisciplineText;

    [ObservableProperty] private ObservableCollection<TeacherDto> _teachers = new();
    [ObservableProperty] private TeacherDto? _selectedTeacher;
    [ObservableProperty] private ObservableCollection<CurriculumDto> _curricula = new();
    [ObservableProperty] private CurriculumDto? _selectedCurriculum;
    [ObservableProperty] private ObservableCollection<CurriculumItemDto> _disciplines = new();
    [ObservableProperty] private CurriculumItemDto? _selectedDiscipline;
    [ObservableProperty] private string _disciplineText = string.Empty;
    [ObservableProperty] private ObservableCollection<CurriculumItemDto> _disciplineSuggestions = new();
    [ObservableProperty] private bool _isDisciplineSuggestionsOpen;
    [ObservableProperty] private ObservableCollection<WorkloadDto> _workloads = new();
    [ObservableProperty] private WorkloadDto? _selectedWorkload;

    public bool HasSelectedWorkload => SelectedWorkload is not null;

    public WorkloadViewModel(IApiClient api)
    {
        _api = api;
        _ = LoadAsync();
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            var teachers = await _api.GetTeachersAsync() ?? new List<TeacherDto>();
            var curricula = await _api.GetCurriculaAsync() ?? new List<CurriculumDto>();
            var workloads = await _api.GetWorkloadsAsync() ?? new List<WorkloadDto>();

            Teachers = new ObservableCollection<TeacherDto>(teachers);
            Curricula = new ObservableCollection<CurriculumDto>(curricula);
            Workloads = new ObservableCollection<WorkloadDto>(workloads);

            SelectedTeacher = Teachers.FirstOrDefault();
            SelectedCurriculum = Curricula.FirstOrDefault();
            SelectedWorkload = null;
        }
        catch
        {
            ErrorMessage = "Не удалось загрузить нагрузку преподавателей.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    partial void OnSelectedWorkloadChanged(WorkloadDto? value) =>
        OnPropertyChanged(nameof(HasSelectedWorkload));

    partial void OnSelectedCurriculumChanged(CurriculumDto? value) =>
        _ = LoadDisciplinesAsync(value?.Id);

    private async Task LoadDisciplinesAsync(int? curriculumId)
    {
        Disciplines = new ObservableCollection<CurriculumItemDto>();
        DisciplineSuggestions = new ObservableCollection<CurriculumItemDto>();
        SelectedDiscipline = null;
        DisciplineText = string.Empty;

        if (!curriculumId.HasValue)
            return;

        try
        {
            var detail = await _api.GetCurriculumAsync(curriculumId.Value);
            if (detail is null)
                return;

            var items = detail.Items.OrderBy(item => item.Index).ToList();
            Disciplines = new ObservableCollection<CurriculumItemDto>(items);
            SelectedDiscipline = items.FirstOrDefault();
        }
        catch
        {
            // Список дисциплин не критичен: показываем пустое поле.
        }
    }

    partial void OnSelectedDisciplineChanged(CurriculumItemDto? value)
    {
        if (_syncingDisciplineText)
            return;

        var label = value?.SearchLabel ?? string.Empty;
        if (string.Equals(DisciplineText, label, StringComparison.Ordinal))
            return;

        _syncingDisciplineText = true;
        DisciplineText = label;
        _syncingDisciplineText = false;
        IsDisciplineSuggestionsOpen = false;
        DisciplineSuggestions = new ObservableCollection<CurriculumItemDto>();
    }

    partial void OnDisciplineTextChanged(string value)
    {
        if (_syncingDisciplineText)
            return;

        if (string.IsNullOrWhiteSpace(value))
        {
            DisciplineSuggestions = new ObservableCollection<CurriculumItemDto>();
            IsDisciplineSuggestionsOpen = false;
            return;
        }

        var matches = Disciplines
            .Where(item => SearchText.Matches(value, item.DisciplineName, item.Code))
            .Take(12)
            .ToList();

        DisciplineSuggestions = new ObservableCollection<CurriculumItemDto>(matches);
        IsDisciplineSuggestionsOpen = matches.Count > 0;
    }

    [RelayCommand]
    private void SelectDisciplineSuggestion(CurriculumItemDto? discipline)
    {
        if (discipline is null)
            return;

        _syncingDisciplineText = true;
        DisciplineText = discipline.SearchLabel;
        SelectedDiscipline = discipline;
        _syncingDisciplineText = false;
        IsDisciplineSuggestionsOpen = false;
        DisciplineSuggestions = new ObservableCollection<CurriculumItemDto>();
    }

    [RelayCommand]
    private async Task AddWorkloadAsync()
    {
        ErrorMessage = null;

        if (SelectedTeacher is null)
        {
            ErrorMessage = "Выберите преподавателя";
            return;
        }

        if (SelectedDiscipline is null ||
            (!string.IsNullOrWhiteSpace(DisciplineText) &&
             !string.Equals(DisciplineText, SelectedDiscipline.SearchLabel,
                 StringComparison.Ordinal)))
        {
            var match = ResolveDiscipline(DisciplineText);
            if (match is null)
            {
                ErrorMessage = "Выберите дисциплину из учебного плана";
                return;
            }

            SelectedDiscipline = match;
        }

        var result = await _api.CreateWorkloadAsync(new WorkloadRequest
        {
            TeacherId = SelectedTeacher.Id,
            DisciplineId = SelectedDiscipline!.DisciplineId,
            CurriculumId = SelectedCurriculum?.Id
        });

        if (!result.Success)
        {
            ErrorMessage = result.Error;
            return;
        }

        await LoadAsync();
    }

    /// <summary>
    /// Ищет строку плана по введённому индексу или названию с нормализацией.
    /// Возвращает совпадение только при его однозначности.
    /// </summary>
    private CurriculumItemDto? ResolveDiscipline(string? text)
    {
        var normalized = SearchText.Normalize(text);
        if (normalized.Length == 0)
            return null;

        var matches = Disciplines
            .Where(item => SearchText.Normalize(item.DisciplineName) == normalized ||
                           SearchText.Normalize(item.Code) == normalized)
            .ToList();

        return matches.Count == 1 ? matches[0] : null;
    }

    [RelayCommand]
    private async Task DeleteWorkloadAsync()
    {
        if (SelectedWorkload is null)
            return;

        IsBusy = true;
        try
        {
            var result = await _api.DeleteWorkloadAsync(SelectedWorkload.Id);
            if (!result.Success)
            {
                ErrorMessage = result.Error;
                return;
            }

            await LoadAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }
}
