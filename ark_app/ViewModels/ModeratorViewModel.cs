using ark_app.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Material.Icons;

namespace ark_app.ViewModels;

public partial class ModeratorViewModel : ObservableObject
{
    private readonly IApiClient _api;
    private readonly Func<Task> _logout;

    public string Role => _api.CurrentUserRole ?? "Methodologist";
    public string RoleTitle => Role == "Admin" ? "Администратор" : "Методист";
    public string UserInitials => Role == "Admin" ? "АД" : "МЕ";

    [ObservableProperty] private object? _currentPage;
    [ObservableProperty] private string _currentSection = "Обзор";
    [ObservableProperty] private bool _isPaneOpen = true;

    public ModeratorViewModel(IApiClient api, Func<Task> logout)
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
    private void ShowGroups() => SetPage(new GroupsViewModel(_api), "Группы");

    [RelayCommand]
    private void ShowDisciplines() => SetPage(new DisciplinesViewModel(_api), "Дисциплины");

    [RelayCommand]
    private void ShowCabinets() => SetPage(new CabinetsViewModel(_api), "Кабинеты");

    [RelayCommand]
    private void ShowSchedule() =>
        SetPage(
            new PlaceholderViewModel(
                "Расписание",
                "Конструктор расписания появится в следующем модуле. Сейчас доступны справочники и группы.",
                MaterialIconKind.CalendarMonth),
            "Расписание");

    [RelayCommand]
    private async Task LogoutAsync() => await _logout();
}
