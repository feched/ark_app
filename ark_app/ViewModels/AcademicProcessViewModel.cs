using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using ark_app.Models;
using ark_app.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ark_app.ViewModels;

/// <summary>Учебный процесс: группы и дисциплины.</summary>
public partial class AcademicProcessViewModel : AdminPageViewModelBase
{
    private readonly IApiClient _api;

    [ObservableProperty] private ObservableCollection<GroupDto> _groups = new();
    [ObservableProperty] private ObservableCollection<CorpusDto> _corpuses = new();
    [ObservableProperty] private ObservableCollection<CourseDto> _courses = new();
    [ObservableProperty] private ObservableCollection<SpecializationDto> _specializations = new();
    [ObservableProperty] private ObservableCollection<DisciplineDto> _disciplines = new();

    // Группы
    [ObservableProperty] private GroupDto? _selectedGroup;
    [ObservableProperty] private bool _isGroupEditorOpen;
    [ObservableProperty] private int? _editingGroupId;
    [ObservableProperty] private string _groupNumber = string.Empty;
    [ObservableProperty] private CorpusDto? _groupCorpus;
    [ObservableProperty] private CourseDto? _groupCourse;
    [ObservableProperty] private SpecializationDto? _groupSpecialization;

    // Дисциплины
    [ObservableProperty] private DisciplineDto? _selectedDiscipline;
    [ObservableProperty] private bool _isDisciplineEditorOpen;
    [ObservableProperty] private int? _editingDisciplineId;
    [ObservableProperty] private string _disciplineName = string.Empty;

    public AcademicProcessViewModel(IApiClient api)
    {
        _api = api;
        _ = LoadAsync();
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true;
        try
        {
            var groups = await _api.GetGroupsAsync() ?? new();
            var corpuses = await _api.GetCorpusesAsync() ?? new();
            var courses = await _api.GetCoursesAsync() ?? new();
            var specializations = await _api.GetSpecializationsAsync() ?? new();
            var disciplines = await _api.GetDisciplinesAsync() ?? new();

            Groups.Clear();
            foreach (var group in groups)
                Groups.Add(group);

            Corpuses.Clear();
            foreach (var corpus in corpuses)
                Corpuses.Add(corpus);

            Courses.Clear();
            foreach (var course in courses)
                Courses.Add(course);

            Specializations.Clear();
            foreach (var specialization in specializations)
                Specializations.Add(specialization);

            Disciplines.Clear();
            foreach (var discipline in disciplines)
                Disciplines.Add(discipline);

            SelectedGroup = null;
            SelectedDiscipline = null;
        }
        finally
        {
            IsBusy = false;
        }
    }

    // --- Группы ---

    [RelayCommand]
    private void AddGroup()
    {
        ErrorMessage = null;
        EditingGroupId = null;
        GroupNumber = string.Empty;
        GroupCorpus = Corpuses.FirstOrDefault();
        GroupCourse = Courses.FirstOrDefault();
        GroupSpecialization = Specializations.FirstOrDefault();
        IsGroupEditorOpen = true;
    }

    [RelayCommand]
    private void EditGroup()
    {
        if (SelectedGroup is null)
            return;

        ErrorMessage = null;
        EditingGroupId = SelectedGroup.Id;
        GroupNumber = SelectedGroup.NumberGroup;
        GroupCorpus = Corpuses.FirstOrDefault(c => c.Id == SelectedGroup.CorpusId);
        GroupCourse = Courses.FirstOrDefault(c => c.Id == SelectedGroup.CourseId);
        GroupSpecialization = Specializations.FirstOrDefault(s => s.Id == SelectedGroup.SpecializationId);
        IsGroupEditorOpen = true;
    }

    [RelayCommand]
    private void CancelGroup() => IsGroupEditorOpen = false;

    [RelayCommand]
    private async Task SaveGroupAsync()
    {
        if (string.IsNullOrWhiteSpace(GroupNumber) ||
            GroupCorpus is null ||
            GroupCourse is null ||
            GroupSpecialization is null)
        {
            ErrorMessage = "Заполните номер, корпус, курс и специальность";
            return;
        }

        var result = EditingGroupId.HasValue
            ? await _api.UpdateGroupAsync(
                EditingGroupId.Value,
                GroupNumber.Trim(),
                GroupCorpus.Id,
                GroupSpecialization.Id,
                GroupCourse.Id)
            : await _api.CreateGroupAdminAsync(
                GroupNumber.Trim(),
                GroupCorpus.Id,
                GroupSpecialization.Id,
                GroupCourse.Id);

        if (!result.Success)
        {
            ErrorMessage = result.Error;
            return;
        }

        IsGroupEditorOpen = false;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task DeleteGroupAsync()
    {
        if (SelectedGroup is null)
            return;

        var group = SelectedGroup;
        await RequestDeleteAsync(
            "Группа",
            group.NumberGroup,
            () => _api.GetDependenciesAsync("groups", group.Id),
            async () =>
            {
                var result = await _api.DeleteAsync("groups", group.Id, cascade: true);
                if (result.Success)
                    await LoadAsync();
                return result.Success;
            });
    }

    // --- Дисциплины ---

    [RelayCommand]
    private void AddDiscipline()
    {
        ErrorMessage = null;
        EditingDisciplineId = null;
        DisciplineName = string.Empty;
        IsDisciplineEditorOpen = true;
    }

    [RelayCommand]
    private void EditDiscipline()
    {
        if (SelectedDiscipline is null)
            return;

        ErrorMessage = null;
        EditingDisciplineId = SelectedDiscipline.Id;
        DisciplineName = SelectedDiscipline.NameDiscipline;
        IsDisciplineEditorOpen = true;
    }

    [RelayCommand]
    private void CancelDiscipline() => IsDisciplineEditorOpen = false;

    [RelayCommand]
    private async Task SaveDisciplineAsync()
    {
        if (string.IsNullOrWhiteSpace(DisciplineName))
        {
            ErrorMessage = "Название дисциплины обязательно";
            return;
        }

        var request = new DisciplineRequest { NameDiscipline = DisciplineName.Trim() };
        var result = EditingDisciplineId.HasValue
            ? await _api.UpdateDisciplineAsync(EditingDisciplineId.Value, request)
            : await _api.CreateDisciplineAdminAsync(request);

        if (!result.Success)
        {
            ErrorMessage = result.Error;
            return;
        }

        IsDisciplineEditorOpen = false;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task DeleteDisciplineAsync()
    {
        if (SelectedDiscipline is null)
            return;

        var discipline = SelectedDiscipline;
        await RequestDeleteAsync(
            "Дисциплина",
            discipline.NameDiscipline,
            () => _api.GetDependenciesAsync("disciplines", discipline.Id),
            async () =>
            {
                var result = await _api.DeleteAsync("disciplines", discipline.Id, cascade: true);
                if (result.Success)
                    await LoadAsync();
                return result.Success;
            });
    }
}
