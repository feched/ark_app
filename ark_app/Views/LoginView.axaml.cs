using System;
using System.Diagnostics;
using ark_app.Models;
using ark_app.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace ark_app.Views;

public partial class LoginView : UserControl
{
    public LoginView()
    {
        InitializeComponent();
    }

    /// <summary>
    /// При фокусе на поле логина показываем сохранённые учётные записи
    /// (как в браузере). Открытие откладываем на следующий цикл диспетчера,
    /// чтобы клик по полю не закрыл Popup как «внешний».
    /// </summary>
    private void OnLoginFieldGotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (DataContext is not LoginViewModel vm || !vm.CanAutoOpenSavedCredentials)
            return;

        Dispatcher.UIThread.Post(() =>
        {
            if (DataContext is LoginViewModel current && current.CanAutoOpenSavedCredentials)
                current.OpenSavedCredentialsCommand.Execute(null);
        });
    }

    /// <summary>Выбор сохранённой записи: подставляет логин и пароль и закрывает список.</summary>
    private void OnSavedCredentialClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not LoginViewModel vm)
            return;

        if (sender is Button { DataContext: SavedCredential credential })
            vm.SelectSavedCredentialCommand.Execute(credential);

        e.Handled = true;
    }

    /// <summary>Удаление сохранённой записи из списка.</summary>
    private void OnDeleteSavedCredentialClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not LoginViewModel vm)
            return;

        if (sender is Button { DataContext: SavedCredential credential })
            vm.DeleteSavedCredentialCommand.Execute(credential);

        e.Handled = true;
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
        if (DataContext is not LoginViewModel viewModel)
            return;

        // Esc закрывает список сохранённых учётных данных.
        if (e.Key == Key.Escape && viewModel.IsSavedCredentialsOpen)
        {
            viewModel.CloseSavedCredentialsCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key != Key.Enter)
            return;

        if (viewModel.LoginCommand.CanExecute(null))
            viewModel.LoginCommand.Execute(null);
    }
}
