using System;
using System.Diagnostics;
using ark_app.Services;
using ark_app.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace ark_app.Views;

public partial class LoginView : UserControl
{
    public LoginView()
    {
        InitializeComponent();
    }

    // Обработчик клика по почте
    private void OnSupportEmailClick(object? sender, PointerPressedEventArgs e)
    {
        try
        {
            // Открываем почтовый клиент по умолчанию
            Process.Start(new ProcessStartInfo
            {
                FileName = "mailto:kolledz526@gmail.com",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Ошибка при открытии почты: {ex.Message}");
        }
    }

    private void OnStudentClick(object? sender, RoutedEventArgs e)
    {
        var mainWindow = TopLevel.GetTopLevel(this) as MainWindow;
        if (mainWindow == null) return;

        // Защита от повторного клика / двойного вызова
        if (mainWindow.MainContent.Content is StudentView)
            return;

        // Освобождаем визуального родителя у текущего контента
        mainWindow.MainContent.Content = null;

        var studentVm = new StudentViewModel(new ApiClient());
        var studentView = new StudentView { DataContext = studentVm };

        mainWindow.MainContent.Content = studentView;
        mainWindow.WindowState = WindowState.Maximized;
    }
}