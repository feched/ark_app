using ark_app.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ark_app.ViewModels;

public partial class AdminViewModel : ObservableObject
{
    private readonly IApiClient _api;
    private readonly Func<Task> _logout;

    private UsersViewModel? _users;
    private InfrastructureViewModel? _infrastructure;
    private AcademicProcessViewModel? _academicProcess;
    private WorkloadViewModel? _workload;
    private CurriculaViewModel? _curricula;
    private ScheduleEditorViewModel? _schedule;
    private ClassTeachersViewModel? _classTeachers;

    public string Role => "Admin";
    public string RoleTitle => "Администратор";
    public string UserInitials => "АД";

    [ObservableProperty] private object? _currentPage;
    [ObservableProperty] private string _currentSection = "Пользователи";
    [ObservableProperty] private bool _isPaneOpen = true;

    /// <summary>
    /// Входящие уведомления преподавателей. Администратор — расширенный методист:
    /// видит все уведомления и работает с ними так же, как методист.
    /// </summary>
    public NotesSectionViewModel Notes { get; }

    public AdminViewModel(IApiClient api, Func<Task> logout)
    {
        _api = api;
        _logout = logout;
        Notes = new NotesSectionViewModel(api, autoLoad: false);
        ShowUsers();
        _ = Notes.RefreshUnreadAsync();
    }

    private void SetPage(object page, string section)
    {
        CurrentPage = page;
        CurrentSection = section;
    }

    [RelayCommand]
    private void TogglePane() => IsPaneOpen = !IsPaneOpen;

    [RelayCommand]
    private void ShowUsers() => SetPage(Users, "Пользователи");

    [RelayCommand]
    private void ShowInfrastructure() => SetPage(Infrastructure, "Инфраструктура");

    [RelayCommand]
    private void ShowAcademicProcess() => SetPage(AcademicProcess, "Учебный процесс");

    [RelayCommand]
    private void ShowWorkload() => SetPage(Workload, "Нагрузка");

    [RelayCommand]
    private void ShowCurricula() => SetPage(Curricula, "Учебные планы");

    [RelayCommand]
    private void ShowSchedule() => SetPage(Schedule, "Расписание");

    [RelayCommand]
    private void ShowClassTeachers() => SetPage(ClassTeachers, "Классное руководство");

    private UsersViewModel Users => _users ??= new UsersViewModel(_api);
    private InfrastructureViewModel Infrastructure => _infrastructure ??= new InfrastructureViewModel(_api);
    private AcademicProcessViewModel AcademicProcess => _academicProcess ??= new AcademicProcessViewModel(_api);
    private WorkloadViewModel Workload => _workload ??= new WorkloadViewModel(_api);
    private CurriculaViewModel Curricula => _curricula ??= new CurriculaViewModel(_api);
    private ScheduleEditorViewModel Schedule => _schedule ??= new ScheduleEditorViewModel(_api);
    private ClassTeachersViewModel ClassTeachers => _classTeachers ??= new ClassTeachersViewModel(_api);

    [RelayCommand]
    private async Task LogoutAsync() => await _logout();
}
