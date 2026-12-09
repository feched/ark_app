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
    [ObservableProperty] private ObservableCollection<SubgroupDto> _subgroups = new();
    [ObservableProperty] private ObservableCollection<CorpusDto> _corpuses = new();
    [ObservableProperty] private ObservableCollection<CourseDto> _courses = new();
    [ObservableProperty] private ObservableCollection<SpecializationDto> _specializations = new();
    [ObservableProperty] private ObservableCollection<DisciplineDto> _disciplines = new();

    // Группы
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedGroup))]
    private GroupDto? _selectedGroup;
    [ObservableProperty] private bool _isGroupEditorOpen;
    [ObservableProperty] private int? _editingGroupId;
    [ObservableProperty] private string _groupNumber = string.Empty;
    [ObservableProperty] private CorpusDto? _groupCorpus;
    [ObservableProperty] private CourseDto? _groupCourse;
    [ObservableProperty] private SpecializationDto? _groupSpecialization;

    // Подгруппы
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedSubgroup))]
    private SubgroupDto? _selectedSubgroup;
    [ObservableProperty] private bool _isSubgroupEditorOpen;
    [ObservableProperty] private int? _editingSubgroupId;
    [ObservableProperty] private GroupDto? _subgroupGroup;
    [ObservableProperty] private string _subgroupNumber = string.Empty;

    // Специализации
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedSpecialization))]
    private SpecializationDto? _selectedSpecialization;
    [ObservableProperty] private bool _isSpecializationEditorOpen;
    [ObservableProperty] private int? _editingSpecializationId;
    [ObservableProperty] private string _specializationCode = string.Empty;
    [ObservableProperty] private string _specializationName = string.Empty;
    [ObservableProperty] private string _specializationShortName = string.Empty;

    // Дисциплины
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedDiscipline))]
    private DisciplineDto? _selectedDiscipline;
    [ObservableProperty] private bool _isDisciplineEditorOpen;
    [ObservableProperty] private int? _editingDisciplineId;
    [ObservableProperty] private string _disciplineName = string.Empty;

    public bool HasSelectedGroup => SelectedGroup is not null;
    public bool HasSelectedSubgroup => SelectedSubgroup is not null;
    public bool HasSelectedSpecialization => SelectedSpecialization is not null;
    public bool HasSelectedDiscipline => SelectedDiscipline is not null;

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
            var subgroups = await _api.GetSubgroupsAsync() ?? new();
            var corpuses = await _api.GetCorpusesAsync() ?? new();
            var courses = await _api.GetCoursesAsync() ?? new();
            var specializations = await _api.GetSpecializationsAsync() ?? new();
            var disciplines = await _api.GetDisciplinesAsync() ?? new();

            Groups.Clear();
            foreach (var group in groups)
                Groups.Add(group);

            Subgroups.Clear();
            foreach (var subgroup in subgroups)
                Subgroups.Add(subgroup);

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
            SelectedSubgroup = null;
            SelectedSpecialization = null;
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

    // --- Подгруппы ---

    [RelayCommand]
    private void AddSubgroup()
    {
        ErrorMessage = null;
        EditingSubgroupId = null;
        SubgroupNumber = string.Empty;
        SubgroupGroup = Groups.FirstOrDefault();
        IsSubgroupEditorOpen = true;
    }

    [RelayCommand]
    private void EditSubgroup()
    {
        if (SelectedSubgroup is null)
            return;

        ErrorMessage = null;
        EditingSubgroupId = SelectedSubgroup.Id;
        SubgroupNumber = SelectedSubgroup.NumberSubgroup;
        SubgroupGroup = Groups.FirstOrDefault(g => g.Id == SelectedSubgroup.GroupId);
        IsSubgroupEditorOpen = true;
    }

    [RelayCommand]
    private void CancelSubgroup() => IsSubgroupEditorOpen = false;

    [RelayCommand]
    private async Task SaveSubgroupAsync()
    {
        if (SubgroupGroup is null)
        {
            ErrorMessage = "Выберите группу";
            return;
        }
        if (string.IsNullOrWhiteSpace(SubgroupNumber))
        {
            ErrorMessage = "Номер подгруппы обязателен";
            return;
        }

        var request = new SubgroupRequest
        {
            GroupId = SubgroupGroup.Id,
            NumberSubgroup = SubgroupNumber.Trim()
        };

        var result = EditingSubgroupId.HasValue
            ? await _api.UpdateSubgroupAsync(EditingSubgroupId.Value, request)
            : await _api.CreateSubgroupAsync(request);

        if (!result.Success)
        {
            ErrorMessage = result.Error;
            return;
        }

        IsSubgroupEditorOpen = false;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task DeleteSubgroupAsync()
    {
        if (SelectedSubgroup is null)
            return;

        var subgroup = SelectedSubgroup;
        await RequestDeleteAsync(
            "Подгруппа",
            subgroup.DisplayName,
            () => _api.GetDependenciesAsync("subgroups", subgroup.Id),
            async () =>
            {
                var result = await _api.DeleteAsync("subgroups", subgroup.Id, cascade: true);
                if (result.Success)
                    await LoadAsync();
                return result.Success;
            });
    }

    // --- Специализации ---

    [RelayCommand]
    private void AddSpecialization()
    {
        ErrorMessage = null;
        EditingSpecializationId = null;
        SpecializationCode = string.Empty;
        SpecializationName = string.Empty;
        SpecializationShortName = string.Empty;
        IsSpecializationEditorOpen = true;
    }

    [RelayCommand]
    private void EditSpecialization()
    {
        if (SelectedSpecialization is null)
            return;

        ErrorMessage = null;
        EditingSpecializationId = SelectedSpecialization.Id;
        SpecializationCode = SelectedSpecialization.CodeSpecialization;
        SpecializationName = SelectedSpecialization.NameSpecialization;
        SpecializationShortName = SelectedSpecialization.ShortName;
        IsSpecializationEditorOpen = true;
    }

    [RelayCommand]
    private void CancelSpecialization() => IsSpecializationEditorOpen = false;

    [RelayCommand]
    private async Task SaveSpecializationAsync()
    {
        if (string.IsNullOrWhiteSpace(SpecializationCode))
        {
            ErrorMessage = "Код специализации обязателен";
            return;
        }
        if (string.IsNullOrWhiteSpace(SpecializationName))
        {
            ErrorMessage = "Название специализации обязательно";
            return;
        }

        var request = new SpecializationRequest
        {
            CodeSpecialization = SpecializationCode.Trim(),
            NameSpecialization = SpecializationName.Trim(),
            ShortName = SpecializationShortName.Trim()
        };

        var result = EditingSpecializationId.HasValue
            ? await _api.UpdateSpecializationAsync(EditingSpecializationId.Value, request)
            : await _api.CreateSpecializationAsync(request);

        if (!result.Success)
        {
            ErrorMessage = result.Error;
            return;
        }

        IsSpecializationEditorOpen = false;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task DeleteSpecializationAsync()
    {
        if (SelectedSpecialization is null)
            return;

        var specialization = SelectedSpecialization;
        await RequestDeleteAsync(
            "Специализация",
            specialization.DisplayName,
            () => _api.GetDependenciesAsync("specializations", specialization.Id),
            async () =>
            {
                var result = await _api.DeleteAsync("specializations", specialization.Id, cascade: true);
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
