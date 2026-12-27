using System.Collections.ObjectModel;
using System.Net.Http;
using ark_app.Models;
using ark_app.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ark_app.ViewModels;

public partial class LoginViewModel : ObservableObject
{
    public const int SlideCount = 4;

    private readonly IApiClient _api;
    private readonly ICredentialsStore _credentials;

    public event Action<string>? OnLoginSuccess;
    public event Action? OnPublicScheduleRequested;

    [ObservableProperty] private string _login = string.Empty;
    [ObservableProperty] private string _password = string.Empty;
    [ObservableProperty] private bool _rememberMe = true;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private bool _isPasswordVisible;

    /// <summary>Сохранённые учётные записи для выпадающего списка под полем логина.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSavedCredentials))]
    private ObservableCollection<SavedCredential> _savedCredentials = new();

    /// <summary>Видимость выпадающего списка сохранённых учётных данных.</summary>
    [ObservableProperty] private bool _isSavedCredentialsOpen;

    private DateTime _savedCredentialsClosedAt = DateTime.MinValue;

    public bool HasSavedCredentials => SavedCredentials.Count > 0;

    /// <summary>
    /// Можно ли раскрывать список автоматически при фокусе на поле логина.
    /// Сразу после выбора/закрытия список не открывается повторно: при
    /// закрытии Popup фокус возвращается в поле логина и снова вызывает
    /// GotFocus, из-за чего окно выглядело «залипшим».
    /// </summary>
    public bool CanAutoOpenSavedCredentials =>
        HasSavedCredentials &&
        DateTime.UtcNow - _savedCredentialsClosedAt > TimeSpan.FromMilliseconds(500);

    partial void OnIsSavedCredentialsOpenChanged(bool value)
    {
        if (!value)
            _savedCredentialsClosedAt = DateTime.UtcNow;
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand))]
    private bool _isLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SlideLabel))]
    private int _slideIndex;

    public string SlideLabel => $"{SlideIndex + 1:00} / {SlideCount:00}";

    public LoginViewModel(IApiClient api, ICredentialsStore? credentials = null)
    {
        _api = api;
        _credentials = credentials ?? new CredentialsStore();
        RefreshSavedCredentials();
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
            var login = Login.Trim();
            var success = await _api.LoginAsync(login, Password, RememberMe);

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

            // Успешный вход — обновляем сохранённые учётные данные для следующего входа.
            RememberCredentials(login, Password);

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

    /// <summary>
    /// Сохраняет логин и пароль после успешного входа. Ошибки хранилища
    /// не должны мешать самому входу.
    /// </summary>
    private void RememberCredentials(string login, string password)
    {
        try
        {
            _credentials.Save(login, password);
            RefreshSavedCredentials();
        }
        catch
        {
            // Хранилище недоступно (нет прав на папку профиля) — вход всё равно продолжается.
        }
    }

    private void RefreshSavedCredentials()
    {
        try
        {
            SavedCredentials = new ObservableCollection<SavedCredential>(_credentials.Load());
        }
        catch
        {
            SavedCredentials = new ObservableCollection<SavedCredential>();
        }

        if (!HasSavedCredentials)
            IsSavedCredentialsOpen = false;
    }

    /// <summary>Раскрывает список сохранённых учётных данных (например, по фокусу поля логина).</summary>
    [RelayCommand]
    private void OpenSavedCredentials()
    {
        RefreshSavedCredentials();
        IsSavedCredentialsOpen = HasSavedCredentials;
    }

    /// <summary>Переключает выпадающий список по кнопке-стрелке.</summary>
    [RelayCommand]
    private void ToggleSavedCredentials()
    {
        if (IsSavedCredentialsOpen)
        {
            IsSavedCredentialsOpen = false;
            return;
        }

        RefreshSavedCredentials();
        IsSavedCredentialsOpen = HasSavedCredentials;
    }

    [RelayCommand]
    private void CloseSavedCredentials() => IsSavedCredentialsOpen = false;

    /// <summary>Подставляет логин и пароль выбранной записи и закрывает список.</summary>
    [RelayCommand]
    private void SelectSavedCredential(SavedCredential? credential)
    {
        if (credential is null)
            return;

        Login = credential.Login;
        Password = credential.Password;
        ErrorMessage = null;
        IsPasswordVisible = false;
        IsSavedCredentialsOpen = false;
        OnPropertyChanged(nameof(CanAutoOpenSavedCredentials));
    }

    /// <summary>Удаляет запись из локального хранилища, не меняя введённые поля.</summary>
    [RelayCommand]
    private void DeleteSavedCredential(SavedCredential? credential)
    {
        if (credential is null)
            return;

        try
        {
            _credentials.Delete(credential.Login);
        }
        catch
        {
            // Ошибка удаления не должна ломать форму входа.
        }

        RefreshSavedCredentials();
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
