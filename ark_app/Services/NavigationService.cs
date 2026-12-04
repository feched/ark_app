using ark_app.ViewModels;
using ark_app.Views;
using Avalonia.Controls;

namespace ark_app.Services;

/// <summary>
/// Переключает содержимое одного MainWindow: вход, публичное расписание
/// и рабочие пространства по ролям.
/// </summary>
public sealed class NavigationService
{
    private readonly MainWindow _window;
    private readonly ApiClient _api;

    public NavigationService(MainWindow window, ApiClient api)
    {
        _window = window;
        _api = api;
    }

    public void ShowLogin()
    {
        _window.WindowState = WindowState.Normal;
        _window.CanResize = false;
        _window.Width = 1180;
        _window.Height = 760;
        _window.MinWidth = 980;
        _window.MinHeight = 640;

        var viewModel = new LoginViewModel(_api);
        viewModel.OnLoginSuccess += ShowRole;
        viewModel.OnPublicScheduleRequested += ShowPublicSchedule;

        _window.MainContent.Content = new LoginView { DataContext = viewModel };
    }

    public void ShowRole(string role)
    {
        _window.CanResize = true;
        _window.WindowState = WindowState.Maximized;

        _window.MainContent.Content = role switch
        {
            "Admin" => new AdminView
            {
                DataContext = new AdminViewModel(_api, LogoutAsync)
            },
            "Teacher" => new TeacherView
            {
                DataContext = new TeacherViewModel(_api, LogoutAsync)
            },
            "Student" => new StudentView
            {
                DataContext = new StudentViewModel(_api, LogoutAsync)
            },
            _ => new ModeratorView
            {
                DataContext = new ModeratorViewModel(_api, LogoutAsync)
            }
        };
    }

    public void ShowPublicSchedule()
    {
        _window.CanResize = true;
        _window.WindowState = WindowState.Maximized;

        _window.MainContent.Content = new StudentView
        {
            DataContext = new StudentViewModel(_api, () =>
            {
                ShowLogin();
                return Task.CompletedTask;
            })
        };
    }

    public async Task<bool> TryRestoreSessionAsync()
    {
        if (!await _api.TryRestoreSessionAsync())
            return false;

        ShowRole(_api.CurrentUserRole ?? "Student");
        return true;
    }

    public async Task LogoutAsync()
    {
        await _api.LogoutAsync();
        ShowLogin();
    }
}
