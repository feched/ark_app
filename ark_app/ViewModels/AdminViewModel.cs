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
    private CurriculaViewModel? _curricula;

    public string Role => "Admin";
    public string RoleTitle => "Администратор";
    public string UserInitials => "АД";

    [ObservableProperty] private object? _currentPage;
    [ObservableProperty] private string _currentSection = "Обзор";
    [ObservableProperty] private bool _isPaneOpen = true;

    public AdminViewModel(IApiClient api, Func<Task> logout)
    {
        _api = api;
        _logout = logout;
        ShowDashboard();
    }

    private void SetPage(object page, string section)
    {
        CurrentPage = page;
        CurrentSection = section;
    }

    [RelayCommand]
    private void TogglePane() => IsPaneOpen = !IsPaneOpen;

    [RelayCommand]
    private void ShowDashboard() => SetPage(new DashboardViewModel(Role), "Обзор");

    [RelayCommand]
    private void ShowUsers() => SetPage(Users, "Пользователи");

    [RelayCommand]
    private void ShowInfrastructure() => SetPage(Infrastructure, "Инфраструктура");

    [RelayCommand]
    private void ShowAcademicProcess() => SetPage(AcademicProcess, "Учебный процесс");

    [RelayCommand]
    private void ShowCurricula() => SetPage(Curricula, "Учебные планы");

    private UsersViewModel Users => _users ??= new UsersViewModel(_api);
    private InfrastructureViewModel Infrastructure => _infrastructure ??= new InfrastructureViewModel(_api);
    private AcademicProcessViewModel AcademicProcess => _academicProcess ??= new AcademicProcessViewModel(_api);
    private CurriculaViewModel Curricula => _curricula ??= new CurriculaViewModel(_api);

    [RelayCommand]
    private async Task LogoutAsync() => await _logout();
}
