using System.Collections.Generic;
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
    [ObservableProperty] private ObservableCollection<GroupDto> _selectedGroups = new();
    [ObservableProperty] private ObservableCollection<SubgroupDto> _subgroups = new();
    [ObservableProperty] private ObservableCollection<SubgroupDto> _selectedSubgroups = new();
    [ObservableProperty] private ObservableCollection<CorpusDto> _corpuses = new();
    [ObservableProperty] private ObservableCollection<CourseDto> _courses = new();
    [ObservableProperty] private ObservableCollection<SpecializationDto> _specializations = new();
    [ObservableProperty] private ObservableCollection<SpecializationDto> _selectedSpecializations = new();
    [ObservableProperty] private ObservableCollection<DisciplineDto> _disciplines = new();
    [ObservableProperty] private ObservableCollection<DisciplineDto> _selectedDisciplines = new();

    // Нагрузка преподавателей: дисциплины из учебных планов.
    [ObservableProperty] private ObservableCollection<TeacherDto> _workloadTeachers = new();
    [ObservableProperty] private TeacherDto? _selectedWorkloadTeacher;
    [ObservableProperty] private ObservableCollection<CurriculumDto> _workloadCurricula = new();
    [ObservableProperty] private CurriculumDto? _selectedWorkloadCurriculum;
    [ObservableProperty] private ObservableCollection<CurriculumItemDto> _workloadDisciplines = new();
    [ObservableProperty] private CurriculumItemDto? _selectedWorkloadDiscipline;
    [ObservableProperty] private string _workloadDisciplineText = string.Empty;
    private bool _syncingWorkloadDisciplineText;
    [ObservableProperty] private ObservableCollection<WorkloadDto> _workloads = new();
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedWorkload))]
    private WorkloadDto? _selectedWorkload;

    // Специальности преподавателей: допуск к группам специальностей.
    [ObservableProperty] private ObservableCollection<TeacherSpecializationDto> _teacherSpecializations = new();
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedTeacherSpecialization))]
    private TeacherSpecializationDto? _selectedTeacherSpecialization;
    [ObservableProperty] private SpecializationDto? _selectedTeacherSpecializationToAdd;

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

    // Дисциплины
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedDiscipline))]
    private DisciplineDto? _selectedDiscipline;
    [ObservableProperty] private bool _isDisciplineEditorOpen;
    [ObservableProperty] private int? _editingDisciplineId;
    [ObservableProperty] private string _disciplineName = string.Empty;
    [ObservableProperty] private bool _isEditingDisciplineLinked;

    public bool HasSelectedGroup => SelectedGroup is not null;
    public bool HasSelectedSubgroup => SelectedSubgroup is not null;
    public bool HasSelectedSpecialization => SelectedSpecialization is not null;
    public bool HasSelectedDiscipline => SelectedDiscipline is not null;
    public bool HasSelectedWorkload => SelectedWorkload is not null;
    public bool HasSelectedTeacherSpecialization => SelectedTeacherSpecialization is not null;
    public bool HasSelectedGroups => SelectedGroups.Count > 0;
    public bool HasSelectedSubgroups => SelectedSubgroups.Count > 0;
    public bool HasSelectedSpecializations => SelectedSpecializations.Count > 0;
    public bool HasSelectedDisciplines => SelectedDisciplines.Count > 0;

    public AcademicProcessViewModel(IApiClient api)
    {
        _api = api;
        SelectedGroups.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasSelectedGroups));
        SelectedSubgroups.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasSelectedSubgroups));
        SelectedSpecializations.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasSelectedSpecializations));
        SelectedDisciplines.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasSelectedDisciplines));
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
            var teachers = await _api.GetTeachersAsync() ?? new();
            var curricula = await _api.GetCurriculaAsync() ?? new();
            var workloads = await _api.GetWorkloadsAsync() ?? new();
            var teacherSpecializations = await _api.GetTeacherSpecializationsAsync() ?? new();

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

            WorkloadTeachers.Clear();
            foreach (var teacher in teachers)
                WorkloadTeachers.Add(teacher);

            WorkloadCurricula.Clear();
            foreach (var curriculum in curricula)
                WorkloadCurricula.Add(curriculum);

            Workloads.Clear();
            foreach (var workload in workloads)
                Workloads.Add(workload);

            TeacherSpecializations.Clear();
            foreach (var binding in teacherSpecializations)
                TeacherSpecializations.Add(binding);

            SelectedGroup = null;
            SelectedSubgroup = null;
            SelectedSpecialization = null;
            SelectedDiscipline = null;
            SelectedWorkloadTeacher = WorkloadTeachers.FirstOrDefault();
            SelectedWorkloadCurriculum = WorkloadCurricula.FirstOrDefault();
            SelectedWorkload = null;
            SelectedTeacherSpecialization = null;
            SelectedTeacherSpecializationToAdd = Specializations.FirstOrDefault();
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
        var targets = SelectedGroups.Count > 0
            ? SelectedGroups.ToList()
            : SelectedGroup is null
                ? new List<GroupDto>()
                : new List<GroupDto> { SelectedGroup };

        if (targets.Count == 0)
            return;

        if (targets.Count > 1)
        {
            await RequestDeleteManyAsync(
                "Группы",
                targets.Select(group => group.NumberGroup).ToList(),
                () => DeleteManyAsync(
                    targets.Select(group => (group.Id, group.NumberGroup)).ToList(),
                    id => _api.DeleteAsync("groups", id, cascade: true),
                    LoadAsync));
            return;
        }

        var group = targets[0];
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
        var targets = SelectedSubgroups.Count > 0
            ? SelectedSubgroups.ToList()
            : SelectedSubgroup is null
                ? new List<SubgroupDto>()
                : new List<SubgroupDto> { SelectedSubgroup };

        if (targets.Count == 0)
            return;

        if (targets.Count > 1)
        {
            await RequestDeleteManyAsync(
                "Подгруппы",
                targets.Select(subgroup => subgroup.DisplayName).ToList(),
                () => DeleteManyAsync(
                    targets.Select(subgroup => (subgroup.Id, subgroup.DisplayName)).ToList(),
                    id => _api.DeleteAsync("subgroups", id, cascade: true),
                    LoadAsync));
            return;
        }

        var subgroup = targets[0];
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
            NameSpecialization = SpecializationName.Trim()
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
        var targets = SelectedSpecializations.Count > 0
            ? SelectedSpecializations.ToList()
            : SelectedSpecialization is null
                ? new List<SpecializationDto>()
                : new List<SpecializationDto> { SelectedSpecialization };

        if (targets.Count == 0)
            return;

        if (targets.Count > 1)
        {
            await RequestDeleteManyAsync(
                "Специализации",
                targets.Select(specialization => specialization.DisplayName).ToList(),
                () => DeleteManyAsync(
                    targets.Select(specialization => (specialization.Id, specialization.DisplayName)).ToList(),
                    id => _api.DeleteAsync("specializations", id, cascade: true),
                    LoadAsync));
            return;
        }

        var specialization = targets[0];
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
        IsEditingDisciplineLinked = false;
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
        IsEditingDisciplineLinked = SelectedDiscipline.IsLinkedToCurriculum;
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
        var targets = SelectedDisciplines.Count > 0
            ? SelectedDisciplines.ToList()
            : SelectedDiscipline is null
                ? new List<DisciplineDto>()
                : new List<DisciplineDto> { SelectedDiscipline };

        if (targets.Count == 0)
            return;

        // Дисциплины из учебных планов удалять нельзя — сначала их нужно
        // убрать из плана. Показываем это явно, а не каскадно удаляем план.
        var linked = targets.Where(discipline => discipline.IsLinkedToCurriculum).ToList();
        if (linked.Count > 0)
        {
            ErrorMessage =
                "Нельзя удалить дисциплины, привязанные к учебному плану: " +
                string.Join(", ", linked.Select(discipline => discipline.NameDiscipline)) +
                ". Сначала удалите их из учебного плана.";
            return;
        }

        if (targets.Count > 1)
        {
            await RequestDeleteManyAsync(
                "Дисциплины",
                targets.Select(discipline => discipline.NameDiscipline).ToList(),
                () => DeleteManyAsync(
                    targets.Select(discipline => (discipline.Id, discipline.NameDiscipline)).ToList(),
                    id => _api.DeleteAsync("disciplines", id, cascade: true),
                    LoadAsync));
            return;
        }

        var discipline = targets[0];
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

    // --- Нагрузка преподавателей ---

    partial void OnSelectedWorkloadDisciplineChanged(CurriculumItemDto? value)
    {
        if (_syncingWorkloadDisciplineText)
            return;

        var name = value?.DisciplineName ?? string.Empty;
        if (string.Equals(WorkloadDisciplineText, name, System.StringComparison.Ordinal))
            return;

        _syncingWorkloadDisciplineText = true;
        WorkloadDisciplineText = name;
        _syncingWorkloadDisciplineText = false;
    }

    partial void OnWorkloadDisciplineTextChanged(string value)
    {
        if (_syncingWorkloadDisciplineText)
            return;

        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
            return;

        var exact = WorkloadDisciplines.FirstOrDefault(item =>
            string.Equals(item.DisciplineName, text, System.StringComparison.OrdinalIgnoreCase));

        if (exact is null || ReferenceEquals(exact, SelectedWorkloadDiscipline))
            return;

        _syncingWorkloadDisciplineText = true;
        SelectedWorkloadDiscipline = exact;
        _syncingWorkloadDisciplineText = false;
    }

    partial void OnSelectedWorkloadCurriculumChanged(CurriculumDto? value)
    {
        _ = LoadWorkloadDisciplinesAsync(value?.Id);
    }

    private async Task LoadWorkloadDisciplinesAsync(int? curriculumId)
    {
        WorkloadDisciplines.Clear();
        SelectedWorkloadDiscipline = null;

        if (!curriculumId.HasValue)
            return;

        try
        {
            var detail = await _api.GetCurriculumAsync(curriculumId.Value);
            if (detail is null)
                return;

            foreach (var item in detail.Items.OrderBy(item => item.Index))
                WorkloadDisciplines.Add(item);

            SelectedWorkloadDiscipline = WorkloadDisciplines.FirstOrDefault();
        }
        catch
        {
            // Список дисциплин плана не критичен: показываем то, что уже есть.
        }
    }

    [RelayCommand]
    private async Task AddWorkloadAsync()
    {
        ErrorMessage = null;

        if (SelectedWorkloadTeacher is null)
        {
            ErrorMessage = "Выберите преподавателя";
            return;
        }

        // Пользователь мог ввести название и не выбрать подсказку.
        var typedDiscipline = WorkloadDisciplineText?.Trim();
        if (!string.IsNullOrEmpty(typedDiscipline) &&
            !string.Equals(typedDiscipline, SelectedWorkloadDiscipline?.DisciplineName,
                System.StringComparison.OrdinalIgnoreCase))
        {
            var exact = WorkloadDisciplines.FirstOrDefault(item =>
                string.Equals(item.DisciplineName, typedDiscipline,
                    System.StringComparison.OrdinalIgnoreCase));

            if (exact is null)
            {
                ErrorMessage = "Выберите дисциплину из списка";
                return;
            }

            SelectedWorkloadDiscipline = exact;
        }

        if (SelectedWorkloadDiscipline is null)
        {
            ErrorMessage = "Выберите дисциплину из учебного плана";
            return;
        }

        var request = new WorkloadRequest
        {
            TeacherId = SelectedWorkloadTeacher.Id,
            DisciplineId = SelectedWorkloadDiscipline.DisciplineId,
            CurriculumId = SelectedWorkloadCurriculum?.Id
        };

        var result = await _api.CreateWorkloadAsync(request);
        if (!result.Success)
        {
            ErrorMessage = result.Error;
            return;
        }

        await ReloadWorkloadsAsync();
    }

    [RelayCommand]
    private async Task DeleteWorkloadAsync()
    {
        if (SelectedWorkload is null)
            return;

        ErrorMessage = null;
        var result = await _api.DeleteWorkloadAsync(SelectedWorkload.Id);
        if (!result.Success)
        {
            ErrorMessage = result.Error;
            return;
        }

        await ReloadWorkloadsAsync();
    }

    private async Task ReloadWorkloadsAsync()
    {
        var workloads = await _api.GetWorkloadsAsync() ?? new();
        Workloads.Clear();
        foreach (var workload in workloads)
            Workloads.Add(workload);
        SelectedWorkload = null;
    }

    // --- Специальности преподавателей ---

    [RelayCommand]
    private async Task AddTeacherSpecializationAsync()
    {
        ErrorMessage = null;

        if (SelectedWorkloadTeacher is null)
        {
            ErrorMessage = "Выберите преподавателя";
            return;
        }

        if (SelectedTeacherSpecializationToAdd is null)
        {
            ErrorMessage = "Выберите специальность";
            return;
        }

        var request = new TeacherSpecializationRequest
        {
            TeacherId = SelectedWorkloadTeacher.Id,
            SpecializationId = SelectedTeacherSpecializationToAdd.Id
        };

        var result = await _api.CreateTeacherSpecializationAsync(request);
        if (!result.Success)
        {
            ErrorMessage = result.Error;
            return;
        }

        await ReloadTeacherSpecializationsAsync();
    }

    [RelayCommand]
    private async Task DeleteTeacherSpecializationAsync()
    {
        if (SelectedTeacherSpecialization is null)
            return;

        ErrorMessage = null;
        var result = await _api.DeleteTeacherSpecializationAsync(
            SelectedTeacherSpecialization.Id);
        if (!result.Success)
        {
            ErrorMessage = result.Error;
            return;
        }

        await ReloadTeacherSpecializationsAsync();
    }

    private async Task ReloadTeacherSpecializationsAsync()
    {
        var bindings = await _api.GetTeacherSpecializationsAsync() ?? new();
        TeacherSpecializations.Clear();
        foreach (var binding in bindings)
            TeacherSpecializations.Add(binding);
        SelectedTeacherSpecialization = null;
    }
}
