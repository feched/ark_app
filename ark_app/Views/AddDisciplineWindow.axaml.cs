using Avalonia.Controls;
using Avalonia.Interactivity;
using ark_app.Services;

namespace ark_app.Views;

public partial class AddDisciplineWindow : Window
{
    private readonly ApiClient _api;

    public AddDisciplineWindow(ApiClient api)
    {
        InitializeComponent();
        _api = api;
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close();

    private async void OnAddClick(object? sender, RoutedEventArgs e)
    {
        var name = NameTextBox.Text;
        if (!string.IsNullOrWhiteSpace(name))
        {
            // Отправляем в базу
            await _api.CreateDisciplineAsync(name);
            Close(); // Закрываем окно после успеха
        }
    }
}