using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using ark_app.ViewModels;
using ark_app.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ark_app.ViewModels;

public partial class LoginViewModel : ObservableObject
{
    private readonly ApiClient _api;

    // Событие, чтобы сказать главному окну: "Пользователь вошел!"
    public event System.Action? OnLoginSuccess;

    [ObservableProperty] private string _login = string.Empty;
    [ObservableProperty] private string _password = string.Empty;
    [ObservableProperty] private string? _errorMessage;

    public LoginViewModel(ApiClient api)
    {
        _api = api;
    }

    [RelayCommand]
    private async Task LoginAsync()
    {
        ErrorMessage = null;

        if (string.IsNullOrWhiteSpace(Login) || string.IsNullOrWhiteSpace(Password))
        {
            ErrorMessage = "Введите логин и пароль";
            return;
        }

        bool success = await _api.LoginAsync(Login, Password);

        if (success)
        {
            OnLoginSuccess?.Invoke();
        }
        else
        {
            ErrorMessage = "Неверный логин или пароль";
        }
    }
}