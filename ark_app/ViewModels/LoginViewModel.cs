using System.Net.Http;
using ark_app.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ark_app.ViewModels;

public partial class LoginViewModel : ObservableObject
{
    public const int SlideCount = 4;

    private readonly IApiClient _api;

    public event Action<string>? OnLoginSuccess;
    public event Action? OnPublicScheduleRequested;

    [ObservableProperty] private string _login = string.Empty;
    [ObservableProperty] private string _password = string.Empty;
    [ObservableProperty] private bool _rememberMe = true;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private bool _isPasswordVisible;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand))]
    private bool _isLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SlideLabel))]
    private int _slideIndex;

    public string SlideLabel => $"{SlideIndex + 1:00} / {SlideCount:00}";

    public LoginViewModel(IApiClient api)
    {
        _api = api;
    }

    private bool CanLogin() => !IsLoading;

    [RelayCommand(CanExecute = nameof(CanLogin))]
    private async Task LoginAsync()
    {
        ErrorMessage = null;

        if (string.IsNullOrWhiteSpace(Login) || string.IsNullOrWhiteSpace(Password))
        {
            ErrorMessage = "Введите логин и пароль";
            return;
        }

        IsLoading = true;
        try
        {
            var success = await _api.LoginAsync(Login.Trim(), Password, RememberMe);

            if (!success)
            {
                ErrorMessage = "Неверный логин или пароль";
                return;
            }

            if (string.IsNullOrWhiteSpace(_api.CurrentUserRole))
            {
                ErrorMessage = "Сервер не вернул роль пользователя";
                return;
            }

            OnLoginSuccess?.Invoke(_api.CurrentUserRole);
        }
        catch (HttpRequestException)
        {
            ErrorMessage = "Не удалось подключиться к серверу";
        }
        catch (TaskCanceledException)
        {
            ErrorMessage = "Сервер не отвечает. Попробуйте позже";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private void TogglePasswordVisibility() => IsPasswordVisible = !IsPasswordVisible;

    [RelayCommand]
    private void PreviousSlide() =>
        SlideIndex = (SlideIndex - 1 + SlideCount) % SlideCount;

    [RelayCommand]
    private void NextSlide() =>
        SlideIndex = (SlideIndex + 1) % SlideCount;

    [RelayCommand]
    private void OpenPublicSchedule() => OnPublicScheduleRequested?.Invoke();
}
