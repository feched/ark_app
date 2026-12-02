using ark_app.Services;
using ark_app.ViewModels;
using ark_app.Views;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace ark_app;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var apiClient = new ApiClient();

            // 1. Создаем главное окно
            var mainWindow = new MainWindow();

            // 2. Создаем экран логина
            var loginVm = new LoginViewModel(apiClient);
            var loginView = new LoginView { DataContext = loginVm };

            // 3. Кладем логин в главное окно
            mainWindow.MainContent.Content = loginView;

            // 4. Магия: после логина подменяем контент на ModeratorView
            loginVm.OnLoginSuccess += () =>
            {
                var moderatorVm = new ModeratorViewModel(apiClient);
                var moderatorView = new ModeratorView { DataContext = moderatorVm };

                // Подменяем содержимое на окно модератора
                mainWindow.MainContent.Content = moderatorView;

                // МАГИЯ: Разворачиваем окно на весь экран
                mainWindow.WindowState = WindowState.Maximized;
            };

            desktop.MainWindow = mainWindow;
        }

        base.OnFrameworkInitializationCompleted();
    }
}