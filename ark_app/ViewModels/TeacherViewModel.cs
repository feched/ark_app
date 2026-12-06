using ark_app.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Material.Icons;

namespace ark_app.ViewModels;

public partial class TeacherViewModel : ObservableObject
{
    private readonly Func<Task> _logout;

    public string RoleTitle => "Преподаватель";
    public string UserInitials => "ПР";

    [ObservableProperty] private object? _currentPage;
    [ObservableProperty] private string _currentSection = "Расписание";
    [ObservableProperty] private bool _isPaneOpen = true;

    public TeacherViewModel(IApiClient api, Func<Task> logout)
    {
        _logout = logout;
        ShowSchedule();
    }

    private void SetPage(object page, string section)
    {
        CurrentPage = page;
        CurrentSection = section;
    }

    [RelayCommand]
    private void TogglePane() => IsPaneOpen = !IsPaneOpen;

    [RelayCommand]
    private void ShowSchedule() =>
        SetPage(
            new PlaceholderViewModel(
                "Моё расписание",
                "Здесь появится расписание преподавателя: пары, группы и аудитории на неделю.",
                MaterialIconKind.CalendarMonth),
            "Расписание");

    [RelayCommand]
    private void ShowDisciplines() =>
        SetPage(
            new PlaceholderViewModel(
                "Мои дисциплины",
                "Список дисциплин и закреплённых групп появится в следующем модуле.",
                MaterialIconKind.BookOpenVariant),
            "Дисциплины");

    [RelayCommand]
    private void ShowProfile() =>
        SetPage(
            new PlaceholderViewModel(
                "Профиль",
                "Настройки профиля, контактные данные и смена пароля появятся позже.",
                MaterialIconKind.AccountCircle),
            "Профиль");

    [RelayCommand]
    private async Task LogoutAsync() => await _logout();
}
