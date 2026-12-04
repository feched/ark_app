using ark_app.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Material.Icons;

namespace ark_app.ViewModels;

public partial class AdminViewModel : ObservableObject
{
    private readonly IApiClient _api;
    private readonly Func<Task> _logout;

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
    private void ShowUsers() =>
        SetPage(
            new PlaceholderViewModel(
                "Пользователи",
                "Управление учётными записями и назначение ролей появится в следующем модуле.",
                MaterialIconKind.AccountMultiple),
            "Пользователи");

    [RelayCommand]
    private void ShowRoles() =>
        SetPage(
            new PlaceholderViewModel(
                "Роли и права",
                "Гибкая настройка прав доступа для методистов, преподавателей и студентов.",
                MaterialIconKind.ShieldAccount),
            "Роли и права");

    [RelayCommand]
    private void ShowGroups() => SetPage(new GroupsViewModel(_api), "Группы");

    [RelayCommand]
    private void ShowDisciplines() => SetPage(new DisciplinesViewModel(_api), "Дисциплины");

    [RelayCommand]
    private void ShowCabinets() => SetPage(new CabinetsViewModel(_api), "Кабинеты");

    [RelayCommand]
    private async Task LogoutAsync() => await _logout();
}
