using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using ark_app.Models;
using ark_app.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ark_app.ViewModels;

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

    // Входящие сообщения преподавателей.
    [ObservableProperty] private int _unreadNotesCount;
    [ObservableProperty] private bool _isNotesOpen;
    [ObservableProperty] private ObservableCollection<NoteDto> _inboxNotes = new();
    [ObservableProperty] private bool _isNotesLoading;
    [ObservableProperty] private string? _notesError;

    public bool HasUnreadNotes => UnreadNotesCount > 0;
    public bool HasInboxNotes => InboxNotes.Count > 0;
    public bool HasNotesError => !string.IsNullOrWhiteSpace(NotesError);
    public string UnreadNotesLabel => UnreadNotesCount > 99 ? "99+" : UnreadNotesCount.ToString();

    public ModeratorViewModel(IApiClient api, Func<Task> logout)
    {
        _api = api;
        _logout = logout;
        ShowDashboard();
        _ = RefreshUnreadAsync();
    }

    partial void OnUnreadNotesCountChanged(int value)
    {
        OnPropertyChanged(nameof(HasUnreadNotes));
        OnPropertyChanged(nameof(UnreadNotesLabel));
    }

    partial void OnNotesErrorChanged(string? value) => OnPropertyChanged(nameof(HasNotesError));

    private async Task RefreshUnreadAsync()
    {
        try
        {
            UnreadNotesCount = await _api.GetUnreadNoteCountAsync();
        }
        catch
        {
            // Индикатор не критичен: при ошибке просто не показываем точку.
        }
    }

    [RelayCommand]
    private async Task OpenNotesAsync()
    {
        IsNotesOpen = true;
        await LoadInboxAsync();
    }

    [RelayCommand]
    private void CloseNotes() => IsNotesOpen = false;

    [RelayCommand]
    private async Task LoadInboxAsync()
    {
        IsNotesLoading = true;
        NotesError = null;
        try
        {
            var inbox = await _api.GetNoteInboxAsync();
            if (inbox is null)
            {
                NotesError = "Не удалось загрузить сообщения.";
                return;
            }

            InboxNotes = new ObservableCollection<NoteDto>(inbox.Notes);
            UnreadNotesCount = inbox.UnreadCount;
        }
        catch
        {
            NotesError = "Не удалось загрузить сообщения. Проверьте подключение к API.";
        }
        finally
        {
            IsNotesLoading = false;
            OnPropertyChanged(nameof(HasInboxNotes));
            OnPropertyChanged(nameof(HasNotesError));
        }
    }

    [RelayCommand]
    private async Task MarkNoteReadAsync(NoteDto? note)
    {
        if (note is null || note.IsRead)
            return;

        var result = await _api.MarkNoteReadAsync(note.Id);
        if (!result.Success)
        {
            NotesError = result.Error ?? "Не удалось отметить сообщение прочитанным.";
            return;
        }

        note.IsRead = true;
        UnreadNotesCount = InboxNotes.Count(n => !n.IsRead);
        OnPropertyChanged(nameof(HasInboxNotes));
        // Обновляем отображение статуса внутри карточки.
        InboxNotes = new ObservableCollection<NoteDto>(InboxNotes);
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
