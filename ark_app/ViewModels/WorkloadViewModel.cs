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
    [ObservableProperty] private ObservableCollection<GroupDto> _groups = new();
    [ObservableProperty] private GroupDto? _selectedGroup;
    [ObservableProperty] private ObservableCollection<SubgroupDto> _subgroups = new();
    [ObservableProperty] private SubgroupDto? _selectedSubgroup;
    [ObservableProperty] private ObservableCollection<LessonTypeOption> _lessonTypes = new()
    {
        new LessonTypeOption { Code = "Theory", Name = "Теория" },
        new LessonTypeOption { Code = "Practice", Name = "Практика" }
    };
    [ObservableProperty] private LessonTypeOption? _selectedLessonType;
    [ObservableProperty] private ObservableCollection<SemesterOption> _semesters = new();
    [ObservableProperty] private SemesterOption? _selectedSemester;
    [ObservableProperty] private string _disciplineText = string.Empty;
    [ObservableProperty] private ObservableCollection<CurriculumItemDto> _disciplineSuggestions = new();
    [ObservableProperty] private bool _isDisciplineSuggestionsOpen;
    [ObservableProperty] private ObservableCollection<WorkloadDto> _workloads = new();
    [ObservableProperty] private WorkloadDto? _selectedWorkload;

    public bool HasSelectedWorkload => SelectedWorkload is not null;

    public bool IsPracticeSelected => SelectedLessonType?.Code == "Practice";

    public bool ShowSubgroupSelector =>
        IsPracticeSelected && SelectedDiscipline?.IsSubgrouped == true;

    public string WorkloadsSummary
    {
        get
        {
            if (Workloads.Count == 0)
                return "Строк нагрузки пока нет.";

            if (SelectedDiscipline is not null)
            {
                var rows = Workloads
                    .Where(w => w.DisciplineId == SelectedDiscipline.DisciplineId &&
                                (SelectedCurriculum is null ||
                                 w.CurriculumId == SelectedCurriculum.Id))
                    .ToList();
                if (rows.Count > 0)
                {
                    var total = rows.Sum(w => w.TotalQuantityHours ?? 0);
                    return $"«{SelectedDiscipline.DisciplineName}»: строк — {rows.Count}, итого {total} ч";
                }
            }

            return $"Всего строк нагрузки: {Workloads.Count}";
        }
    }

    public WorkloadViewModel(IApiClient api)
    {
        _api = api;
        SelectedLessonType = LessonTypes.FirstOrDefault();
        UpdateSemesters(null);
        _ = LoadAsync();
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            var selectedTeacherId = SelectedTeacher?.Id;
            var selectedCurriculumId = SelectedCurriculum?.Id;
            var selectedGroupId = SelectedGroup?.Id;

            var teachers = await _api.GetTeachersAsync() ?? new List<TeacherDto>();
            var curricula = await _api.GetCurriculaAsync() ?? new List<CurriculumDto>();
            var workloads = await _api.GetWorkloadsAsync() ?? new List<WorkloadDto>();
            var groups = await _api.GetGroupsAsync() ?? new List<GroupDto>();

            Teachers = new ObservableCollection<TeacherDto>(teachers);
            Curricula = new ObservableCollection<CurriculumDto>(curricula);
            Workloads = new ObservableCollection<WorkloadDto>(workloads);
            Groups = new ObservableCollection<GroupDto>(groups);

            SelectedTeacher = teachers.FirstOrDefault(t => t.Id == selectedTeacherId)
                               ?? Teachers.FirstOrDefault();
            SelectedCurriculum = curricula.FirstOrDefault(c => c.Id == selectedCurriculumId)
                                 ?? Curricula.FirstOrDefault();
            SelectedGroup = groups.FirstOrDefault(g => g.Id == selectedGroupId)
                            ?? Groups.FirstOrDefault();
            SelectedWorkload = null;
            OnPropertyChanged(nameof(WorkloadsSummary));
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

    partial void OnWorkloadsChanged(ObservableCollection<WorkloadDto> value) =>
        OnPropertyChanged(nameof(WorkloadsSummary));

    partial void OnSelectedWorkloadChanged(WorkloadDto? value) =>
        OnPropertyChanged(nameof(HasSelectedWorkload));

    partial void OnSelectedCurriculumChanged(CurriculumDto? value)
    {
        OnPropertyChanged(nameof(WorkloadsSummary));
        _ = LoadDisciplinesAsync(value?.Id);
    }

    partial void OnSelectedGroupChanged(GroupDto? value) =>
        _ = LoadSubgroupsAsync(value?.Id);

    partial void OnSelectedLessonTypeChanged(LessonTypeOption? value)
    {
        OnPropertyChanged(nameof(IsPracticeSelected));
        OnPropertyChanged(nameof(ShowSubgroupSelector));
    }

    /// <summary>
    /// Семестры для выбора: если в строке плана есть часы по семестрам,
    /// показываем только их, иначе — все 12. Предыдущий выбор сохраняется,
    /// если такой семестр доступен.
    /// </summary>
    private void UpdateSemesters(CurriculumItemDto? discipline)
    {
        var numbers = discipline?.SemesterLoads
            .Where(load => load.Hours > 0)
            .Select(load => load.SemesterNumber)
            .Distinct()
            .OrderBy(number => number)
            .ToList() ?? new List<int>();

        if (numbers.Count == 0)
            numbers = Enumerable.Range(1, 12).ToList();

        var previous = SelectedSemester?.Number;
        Semesters = new ObservableCollection<SemesterOption>(
            numbers.Select(number => new SemesterOption { Number = number }));
        SelectedSemester = Semesters.FirstOrDefault(s => s.Number == previous)
                           ?? Semesters.FirstOrDefault();
    }

    private async Task LoadSubgroupsAsync(int? groupId)
    {
        Subgroups = new ObservableCollection<SubgroupDto>();
        SelectedSubgroup = null;

        if (!groupId.HasValue)
            return;

        try
        {
            var subgroups = await _api.GetSubgroupsAsync(groupId.Value)
                            ?? new List<SubgroupDto>();
            if (SelectedGroup?.Id != groupId.Value)
                return;

            Subgroups = new ObservableCollection<SubgroupDto>(subgroups);
            SelectedSubgroup = Subgroups.FirstOrDefault();
        }
        catch
        {
            // Список подгрупп не критичен: показываем пустой выбор.
        }
    }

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
        UpdateSemesters(value);
        OnPropertyChanged(nameof(WorkloadsSummary));
        OnPropertyChanged(nameof(ShowSubgroupSelector));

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

        var lessonType = SelectedLessonType ?? LessonTypes.FirstOrDefault();
        if (lessonType is null)
        {
            ErrorMessage = "Выберите вид занятия";
            return;
        }

        if (SelectedSemester is null)
        {
            ErrorMessage = "Выберите семестр";
            return;
        }

        var isSubgroupedPractice =
            lessonType.Code == "Practice" && SelectedDiscipline!.IsSubgrouped;
        if (isSubgroupedPractice && SelectedSubgroup is null)
        {
            ErrorMessage = "Выберите группу и подгруппу для практики";
            return;
        }

        var result = await _api.CreateWorkloadAsync(new WorkloadRequest
        {
            TeacherId = SelectedTeacher.Id,
            DisciplineId = SelectedDiscipline!.DisciplineId,
            CurriculumId = SelectedCurriculum?.Id,
            GroupId = SelectedGroup?.Id,
            LessonType = lessonType.Code,
            SubgroupId = isSubgroupedPractice ? SelectedSubgroup!.Id : null,
            SemesterNumber = SelectedSemester.Number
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
