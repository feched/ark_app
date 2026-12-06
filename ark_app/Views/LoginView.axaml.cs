using System;
using System.Diagnostics;
using ark_app.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;

namespace ark_app.Views;

public partial class LoginView : UserControl
{
    public LoginView()
    {
        InitializeComponent();
    }

    private void OnSupportEmailClick(object? sender, PointerPressedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "mailto:kolledz526@gmail.com",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Ошибка при открытии почты: {ex.Message}");
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || DataContext is not LoginViewModel viewModel)
            return;

        if (viewModel.LoginCommand.CanExecute(null))
            viewModel.LoginCommand.Execute(null);
    }
}
