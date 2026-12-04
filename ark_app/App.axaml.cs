using ark_app.Services;
using ark_app.Views;
using Avalonia;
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
            var storage = new TokenStorage();
            var apiClient = new ApiClient(storage);
            var mainWindow = new MainWindow();
            var navigation = new NavigationService(mainWindow, apiClient);

            desktop.MainWindow = mainWindow;
            desktop.Exit += (_, _) => apiClient.Dispose();

            navigation.ShowLogin();

            // Если ранее была включена галочка «Запомнить меня»,
            // пробуем восстановить сессию и сразу открыть нужную роль.
            _ = navigation.TryRestoreSessionAsync();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
