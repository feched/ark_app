using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using ark_app.Models;
using ark_app.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ark_app.ViewModels;

/// <summary>
/// Секция входящих уведомлений преподавателей для методиста и администратора.
/// Актуальные уведомления показывают статус («Не прочитано» / «Прочитано»),
/// выполненные уходят во вкладку «Архив», где статус не отображается.
/// </summary>
public partial class NotesSectionViewModel : ObservableObject
{
    private readonly IApiClient _api;
    private readonly bool _autoLoad;

    [ObservableProperty] private int _unreadCount;
    [ObservableProperty] private int _archivedCount;
    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private bool _isArchiveTab;
    [ObservableProperty] private ObservableCollection<NoteDto> _notes = new();
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private string? _statusMessage;

    public bool HasUnread => UnreadCount > 0;
    public string UnreadLabel => UnreadCount > 99 ? "99+" : UnreadCount.ToString();
    public bool HasNotes => Notes.Count > 0;
    public bool HasError => !string.IsNullOrWhiteSpace(Error);
    public bool HasStatusMessage => !string.IsNullOrWhiteSpace(StatusMessage);
    public bool IsInboxTab => !IsArchiveTab;
    public bool IsEmpty => !IsLoading && !HasNotes && !HasError;
    public string EmptyText => IsArchiveTab
        ? "Архив пуст."
        : "Входящих уведомлений нет.";
    public string ArchivedCountLabel => $"Архив ({ArchivedCount})";

    public NotesSectionViewModel(IApiClient api, bool autoLoad = true)
    {
        _api = api;
        _autoLoad = autoLoad;
        if (autoLoad)
            _ = RefreshUnreadAsync();
    }

    partial void OnUnreadCountChanged(int value)
    {
        OnPropertyChanged(nameof(HasUnread));
        OnPropertyChanged(nameof(UnreadLabel));
    }

    partial void OnArchivedCountChanged(int value) => OnPropertyChanged(nameof(ArchivedCountLabel));

    partial void OnErrorChanged(string? value) => OnPropertyChanged(nameof(HasError));

    partial void OnStatusMessageChanged(string? value) => OnPropertyChanged(nameof(HasStatusMessage));

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(IsEmpty));

    partial void OnIsArchiveTabChanged(bool value)
    {
        OnPropertyChanged(nameof(IsInboxTab));
        OnPropertyChanged(nameof(EmptyText));
    }

    /// <summary>Обновляет счётчик непрочитанных для красной точки в шапке.</summary>
    public async Task RefreshUnreadAsync()
    {
        try
        {
            UnreadCount = await _api.GetUnreadNoteCountAsync();
        }
        catch
        {
            // Индикатор не критичен: при ошибке просто не показываем точку.
        }
    }

    [RelayCommand]
    private async Task OpenAsync()
    {
        IsOpen = true;
        IsArchiveTab = false;
        await LoadAsync();
    }

    [RelayCommand]
    private void Close()
    {
        IsOpen = false;
        StatusMessage = null;
    }

    [RelayCommand]
    private async Task ShowInboxAsync()
    {
        IsArchiveTab = false;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task ShowArchiveAsync()
    {
        IsArchiveTab = true;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task RefreshAsync() => await LoadAsync();

    /// <summary>Загружает текущую вкладку: актуальные или архив.</summary>
    [RelayCommand]
    private async Task LoadAsync()
    {
        if (IsLoading)
            return;

        IsLoading = true;
        Error = null;
        try
        {
            var inbox = IsArchiveTab
                ? await _api.GetArchivedNoteInboxAsync()
                : await _api.GetNoteInboxAsync();

            if (inbox is null)
            {
                Error = "Не удалось загрузить уведомления.";
                Notes = new ObservableCollection<NoteDto>();
                return;
            }

            Notes = new ObservableCollection<NoteDto>(inbox.Notes);
            UnreadCount = inbox.UnreadCount;
            ArchivedCount = inbox.ArchivedCount;
        }
        catch
        {
            Error = "Не удалось загрузить уведомления. Проверьте подключение к API.";
            Notes = new ObservableCollection<NoteDto>();
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(HasNotes));
            OnPropertyChanged(nameof(IsEmpty));
        }
    }

    /// <summary>Отмечает уведомление прочитанным (статус «Прочитано»).</summary>
    [RelayCommand]
    private async Task MarkReadAsync(NoteDto? note)
    {
        if (note is null || note.IsRead)
            return;

        Error = null;
        StatusMessage = null;
        var result = await _api.MarkNoteReadAsync(note.Id);
        if (!result.Success)
        {
            Error = result.Error ?? "Не удалось отметить уведомление прочитанным.";
            return;
        }

        await LoadAsync();
    }

    /// <summary>Отмечает уведомление выполненным — оно уходит в архив.</summary>
    [RelayCommand]
    private async Task CompleteAsync(NoteDto? note)
    {
        if (note is null)
            return;

        Error = null;
        StatusMessage = null;
        var result = await _api.CompleteNoteAsync(note.Id);
        if (!result.Success)
        {
            Error = result.Error ?? "Не удалось отметить уведомление выполненным.";
            return;
        }

        StatusMessage = "Уведомление отмечено выполненным и перенесено в архив.";
        await LoadAsync();
    }
}

public partial class ModeratorViewModel : ObservableObject
{
    private readonly IApiClient _api;
    private readonly Func<Task> _logout;

    public string Role => _api.CurrentUserRole ?? "Methodologist";
    public string RoleTitle => Role == "Admin" ? "Администратор" : "Методист";
    public string UserInitials => Role == "Admin" ? "АД" : "МЕ";

    [ObservableProperty] private object? _currentPage;
    [ObservableProperty] private string _currentSection = "Обзор";
    [ObservableProperty] private bool _isPaneOpen = true;

    /// <summary>Входящие уведомления преподавателей (статусы и архив).</summary>
    public NotesSectionViewModel Notes { get; }

    public ModeratorViewModel(IApiClient api, Func<Task> logout)
    {
        _api = api;
        _logout = logout;
        Notes = new NotesSectionViewModel(api, autoLoad: false);
        ShowDashboard();
        _ = Notes.RefreshUnreadAsync();
    }

    private void SetPage(object page, string section)
    {
        CurrentPage = page;
        CurrentSection = section;
    }

    [RelayCommand]
    private void TogglePane() => IsPaneOpen = !IsPaneOpen;

    [RelayCommand]
    private void ShowDashboard() => SetPage(new DashboardViewModel(Role), "Обзор");

    [RelayCommand]
    private void ShowGroups() => SetPage(new GroupsViewModel(_api), "Группы");

    [RelayCommand]
    private void ShowDisciplines() => SetPage(new DisciplinesViewModel(_api), "Дисциплины");

    [RelayCommand]
    private void ShowCabinets() => SetPage(new CabinetsViewModel(_api), "Кабинеты");

    [RelayCommand]
    private void ShowWorkload() => SetPage(new WorkloadViewModel(_api), "Нагрузка");

    [RelayCommand]
    private void ShowSchedule() => SetPage(new ScheduleEditorViewModel(_api), "Расписание");

    [RelayCommand]
    private void ShowClassTeachers() => SetPage(new ClassTeachersViewModel(_api), "Классные руководители");

    [RelayCommand]
    private async Task LogoutAsync() => await _logout();
}
