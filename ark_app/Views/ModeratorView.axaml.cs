using Avalonia.Controls;
using Avalonia.Interactivity;
using ark_app.ViewModels;
using ark_app.Services;

namespace ark_app.Views;

public partial class ModeratorView : UserControl
{
    public ModeratorView()
    {
        InitializeComponent();
    }

    // Получаем ApiClient из ViewModel
    private ApiClient? GetApiClient() => (DataContext as ModeratorViewModel)?._api;

    private async void OnAddDisciplineClick(object? sender, RoutedEventArgs e)
    {
        var api = GetApiClient();
        if (api == null) return;

        var window = new AddDisciplineWindow(api);

        // Получаем главное окно через TopLevel
        var topLevel = TopLevel.GetTopLevel(this);

        // Открываем окно поверх главного
        if (topLevel is Window mainWindow)
        {
            await window.ShowDialog(mainWindow);
        }
    }

    private void OnAddCabinetClick(object? sender, RoutedEventArgs e)
    {
        // Сюда добавим логику для кабинета
    }

    private void OnAddGroupClick(object? sender, RoutedEventArgs e)
    {
        // Сюда добавим логику для группы
    }
}