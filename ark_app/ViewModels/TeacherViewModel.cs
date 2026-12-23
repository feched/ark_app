using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using ark_app.Models;
using ark_app.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ark_app.ViewModels;

/// <summary>
/// Кабинет преподавателя: личное расписание одного дня, переключение
/// предыдущего/следующего дня и статистика нагрузки. Данные приходят по JWT
/// через <c>GET /api/schedule/teacher/me</c>, идентификатор в URL не передаётся.
/// </summary>
public partial class TeacherViewModel : ObservableObject
{
    private static readonly CultureInfo RuCulture = CultureInfo.GetCultureInfo("ru-RU");
    private const int FirstStudyDay = 1; // понедельник
    private const int LastStudyDay = 6;  // суббота

    private readonly IApiClient _api;
    private readonly Func<Task> _logout;

    private TeacherScheduleDto? _schedule;
    private DateTime _weekStart = StartOfWeek(DateTime.Today);
    private bool _suppressReload;

    [ObservableProperty] private object? _currentPage;
    [ObservableProperty] private bool _isScheduleVisible = true;
    [ObservableProperty] private bool _isDisciplinesVisible;
    [ObservableProperty] private bool _isProfileVisible;
    [ObservableProperty] private string _currentSection = "Моё расписание";
    [ObservableProperty] private bool _isPaneOpen = true;

    [ObservableProperty] private int _teacherId;
    [ObservableProperty] private string _teacherFullName = "Преподаватель";
    [ObservableProperty] private string _teacherDisciplineLine = string.Empty;
    [ObservableProperty] private string _userInitials = "ПР";

    [ObservableProperty] private DateTimeOffset? _selectedDate = DateTimeOffset.Now.Date;
    [ObservableProperty] private string _dateHeader = string.Empty;
    [ObservableProperty] private string _weekLabel = string.Empty;
    [ObservableProperty] private ObservableCollection<TeacherDayTabViewModel> _days = new();
    [ObservableProperty] private TeacherDayTabViewModel? _selectedDay;
    [ObservableProperty] private ObservableCollection<TeacherLessonCardViewModel> _lessons = new();
    [ObservableProperty] private ObservableCollection<TeacherDayLoadViewModel> _dayLoads = new();
    [ObservableProperty] private string _selectedDayTitle = string.Empty;
    [ObservableProperty] private string _selectedDaySummary = string.Empty;

    [ObservableProperty] private ObservableCollection<TeacherDisciplineItemDto> _disciplineItems = new();
    [ObservableProperty] private ObservableCollection<TeacherReplacementDto> _replacements = new();
    [ObservableProperty] private bool _isDisciplinesLoading;
    [ObservableProperty] private string? _disciplinesError;

    /// <summary>M18: раздел «Замены» показывается только если замены есть.</summary>
    public bool HasReplacements => Replacements.Count > 0;

    [ObservableProperty] private int _lessonsThisWeek;
    [ObservableProperty] private double _hoursThisWeek;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _isScheduleEmpty;
    [ObservableProperty] private string? _errorMessage;

    [ObservableProperty] private ObservableCollection<int> _semesterOptions = new(Enumerable.Range(1, 12));
    [ObservableProperty] private int _selectedSemester = CurrentSemester();

    [ObservableProperty] private bool _isMessagesOpen;
    [ObservableProperty] private ObservableCollection<NoteRecipientDto> _noteRecipients = new();
    [ObservableProperty] private NoteRecipientDto? _selectedNoteRecipient;
    [ObservableProperty] private string _noteText = string.Empty;
    [ObservableProperty] private ObservableCollection<NoteDto> _sentNotes = new();
    [ObservableProperty] private bool _isNotesLoading;
    [ObservableProperty] private string? _notesError;
    [ObservableProperty] private string? _notesStatus;

    public bool HasNotesError => !string.IsNullOrWhiteSpace(NotesError);
    public bool HasNotesStatus => !string.IsNullOrWhiteSpace(NotesStatus);
    public bool HasSentNotes => SentNotes.Count > 0;
    public bool CanSendNote => !IsNotesLoading && SelectedNoteRecipient is not null &&
                               !string.IsNullOrWhiteSpace(NoteText);

    public string RoleTitle => "Преподаватель";
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool HasDisciplines => !string.IsNullOrWhiteSpace(TeacherDisciplineLine);
    public bool HasDisciplinesError => !string.IsNullOrWhiteSpace(DisciplinesError);
    public bool HasDisciplineItems => DisciplineItems.Count > 0;
    public bool IsDisciplinesEmpty => !IsDisciplinesLoading && !HasDisciplinesError && !HasDisciplineItems;
    public string ProfileName => TeacherFullName;
    public string ProfileRole => RoleTitle;
    public string ProfileDisciplines =>
        HasDisciplines ? TeacherDisciplineLine : "Дисциплины не назначены";
    public string WeekModeLabel => "Учебная неделя";
    public string HoursThisWeekText => FormatHours(HoursThisWeek);
    public string WeekSummary =>
        $"{LessonsThisWeek} {Plural(LessonsThisWeek, "пара", "пары", "пар")} · " +
        $"{HoursThisWeekText} {Plural((int)Math.Round(HoursThisWeek), "час", "часа", "часов")}";

    public TeacherViewModel(IApiClient api, Func<Task> logout, bool autoLoad = true)
    {
        _api = api;
        _logout = logout;
        UpdateDateHeader();

        if (autoLoad)
            _ = InitializeAsync();
    }

    /// <summary>Загружает личное расписание выбранного дня. Повторный вызов безопасен.</summary>
    public async Task InitializeAsync()
    {
        if (IsLoading)
            return;

        IsLoading = true;
        SetError(null);

        try
        {
            var date = SelectedDate?.Date ?? DateTime.Today;
            var schedule = await _api.GetMyTeacherScheduleAsync(date, SelectedSemester);

            if (schedule is null)
            {
                _schedule = null;
                ResetSchedule();
                SetError("Не удалось загрузить расписание преподавателя.");
                return;
            }

            _schedule = schedule;
            TeacherId = schedule.TeacherId;
            TeacherFullName = string.IsNullOrWhiteSpace(schedule.TeacherFullName)
                ? (string.IsNullOrWhiteSpace(schedule.TeacherName) ? "Преподаватель" : schedule.TeacherName)
                : schedule.TeacherFullName;
            TeacherDisciplineLine = schedule.DisciplinesLine;
            UserInitials = BuildInitials(TeacherFullName);

            _weekStart = ParseWeekStart(schedule.WeekStart) ?? StartOfWeek(date);
            RebuildWeek(IsoDayOfWeek(date));
        }
        catch
        {
            _schedule = null;
            ResetSchedule();
            SetError("Не удалось загрузить расписание. Проверьте подключение к API.");
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void ResetSchedule()
    {
        WeekLabel = string.Empty;
        Days = new ObservableCollection<TeacherDayTabViewModel>();
        SelectedDay = null;
        Lessons = new ObservableCollection<TeacherLessonCardViewModel>();
        DayLoads = new ObservableCollection<TeacherDayLoadViewModel>();
        SelectedDayTitle = string.Empty;
        SelectedDaySummary = string.Empty;
        LessonsThisWeek = 0;
        HoursThisWeek = 0;
        IsScheduleEmpty = true;
    }

    private void RebuildWeek(int? preferredDay)
    {
        if (_schedule is null)
            return;

        var entriesByDay = (_schedule.Days ?? new List<ScheduleDayDto>())
            .GroupBy(d => d.DayOfWeek)
            .ToDictionary(g => g.Key, g => g.SelectMany(d => d.Entries).ToList());

        var tabs = new List<TeacherDayTabViewModel>();
        for (var day = FirstStudyDay; day <= LastStudyDay; day++)
        {
            var date = _weekStart.AddDays(day - FirstStudyDay);
            var count = entriesByDay.GetValueOrDefault(day)?.Count ?? 0;

            tabs.Add(new TeacherDayTabViewModel
            {
                DayOfWeek = day,
                Date = date,
                ShortTitle = ShortDayName(day),
                DateText = date.ToString("dd", RuCulture),
                LessonCount = count,
                IsToday = date.Date == DateTime.Today
            });
        }

        var targetDay = preferredDay
                        ?? SelectedDay?.DayOfWeek
                        ?? IsoDayOfWeek(SelectedDate?.Date ?? DateTime.Today);

        _suppressReload = true;
        Days = new ObservableCollection<TeacherDayTabViewModel>(tabs);
        SelectedDay = Days.FirstOrDefault(d => d.DayOfWeek == targetDay) ?? Days.FirstOrDefault();
        _suppressReload = false;

        WeekLabel = FormatWeekLabel(_weekStart);

        var allEntries = entriesByDay.Values.SelectMany(e => e).ToList();
        LessonsThisWeek = allEntries.Count;
        HoursThisWeek = allEntries.Sum(EntryHours);
        OnPropertyChanged(nameof(HoursThisWeekText));
        OnPropertyChanged(nameof(WeekSummary));

        RebuildLessons();
    }

    private void RebuildLessons()
    {
        if (_schedule is null || SelectedDay is null)
        {
            Lessons = new ObservableCollection<TeacherLessonCardViewModel>();
            SelectedDayTitle = string.Empty;
            SelectedDaySummary = string.Empty;
            IsScheduleEmpty = true;
            RebuildDayLoads(null);
            return;
        }

        var day = (_schedule.Days ?? new List<ScheduleDayDto>())
            .FirstOrDefault(d => d.DayOfWeek == SelectedDay.DayOfWeek);

        var entries = (day?.Entries ?? new List<ScheduleEntryDto>())
            .OrderBy(e => e.LessonNumber)
            .ToList();

        var now = DateTime.Now;
        var isToday = SelectedDay.Date.Date == now.Date;

        Lessons = new ObservableCollection<TeacherLessonCardViewModel>(
            entries.Select(entry => BuildLessonCard(entry, isToday, now)));

        var dayHours = entries.Sum(EntryHours);
        SelectedDayTitle = Capitalize(
            $"{FullDayName(SelectedDay.DayOfWeek)}, {SelectedDay.Date.ToString("d MMMM", RuCulture)}");
        SelectedDaySummary =
            $"{entries.Count} {Plural(entries.Count, "пара", "пары", "пар")} · " +
            $"{FormatHours(dayHours)} {Plural((int)Math.Round(dayHours), "час", "часа", "часов")}";
        IsScheduleEmpty = entries.Count == 0;

        RebuildDayLoads(SelectedDay.DayOfWeek);
    }

    private void RebuildDayLoads(int? selectedDay)
    {
        var max = Days.Count == 0 ? 0 : Days.Max(d => d.LessonCount);

        DayLoads = new ObservableCollection<TeacherDayLoadViewModel>(
            Days.Select(day => new TeacherDayLoadViewModel
            {
                DayOfWeek = day.DayOfWeek,
                ShortTitle = day.ShortTitle,
                LessonCount = day.LessonCount,
                IsSelected = day.DayOfWeek == selectedDay,
                BarHeight = day.LessonCount == 0
                    ? 6
                    : 12 + 48.0 * day.LessonCount / Math.Max(1, max)
            }));
    }

    private static TeacherLessonCardViewModel BuildLessonCard(
        ScheduleEntryDto entry,
        bool isToday,
        DateTime now)
    {
        var isCurrent = isToday && IsCurrentLesson(entry, now);

        return new TeacherLessonCardViewModel
        {
            Entry = entry,
            IsCurrent = isCurrent
        };
    }

    private static bool IsCurrentLesson(ScheduleEntryDto entry, DateTime now)
    {
        if (!TimeOnly.TryParseExact(entry.TimeStart, "HH:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var start) ||
            !TimeOnly.TryParseExact(entry.TimeEnd, "HH:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var end))
            return false;

        var current = TimeOnly.FromDateTime(now);
        return current >= start && current <= end;
    }

    private static double EntryHours(ScheduleEntryDto entry)
    {
        if (!TimeOnly.TryParseExact(entry.TimeStart, "HH:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var start) ||
            !TimeOnly.TryParseExact(entry.TimeEnd, "HH:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var end))
            return 0;

        var minutes = (end - start).TotalMinutes;
        return minutes > 0 ? minutes / 60.0 : 0;
    }

    [RelayCommand]
    private void PreviousDay()
    {
        SelectedDate = (SelectedDate ?? DateTimeOffset.Now).AddDays(-1);
    }

    [RelayCommand]
    private void NextDay()
    {
        SelectedDate = (SelectedDate ?? DateTimeOffset.Now).AddDays(1);
    }

    [RelayCommand]
    private void Today()
    {
        SelectedDate = DateTimeOffset.Now.Date;
    }

    [RelayCommand]
    private void ShowSchedule()
    {
        IsScheduleVisible = true;
        IsDisciplinesVisible = false;
        IsProfileVisible = false;
        CurrentPage = null;
        CurrentSection = "Моё расписание";

        if (_schedule is null && !IsLoading)
            _ = InitializeAsync();
    }

    [RelayCommand]
    private async Task ShowDisciplinesAsync()
    {
        IsScheduleVisible = false;
        IsProfileVisible = false;
        IsDisciplinesVisible = true;
        CurrentPage = null;
        CurrentSection = "Мои дисциплины";

        await LoadDisciplinesAsync();
    }

    private async Task LoadDisciplinesAsync()
    {
        if (IsDisciplinesLoading)
            return;

        if (TeacherId <= 0)
        {
            DisciplinesError = "Не удалось определить преподавателя. Обновите расписание.";
            OnPropertyChanged(nameof(HasDisciplinesError));
            return;
        }

        IsDisciplinesLoading = true;
        DisciplinesError = null;
        OnPropertyChanged(nameof(HasDisciplinesError));
        OnPropertyChanged(nameof(IsDisciplinesEmpty));

        try
        {
            var result = await _api.GetTeacherDisciplinesAsync(TeacherId);
            DisciplineItems = new ObservableCollection<TeacherDisciplineItemDto>(
                result?.Disciplines ?? new List<TeacherDisciplineItemDto>());
            Replacements = new ObservableCollection<TeacherReplacementDto>(
                result?.Replacements ?? new List<TeacherReplacementDto>());
        }
        catch
        {
            DisciplineItems = new ObservableCollection<TeacherDisciplineItemDto>();
            Replacements = new ObservableCollection<TeacherReplacementDto>();
            DisciplinesError = "Не удалось загрузить дисциплины. Проверьте подключение к API.";
        }
        finally
        {
            IsDisciplinesLoading = false;
            OnPropertyChanged(nameof(HasDisciplineItems));
            OnPropertyChanged(nameof(HasReplacements));
            OnPropertyChanged(nameof(HasDisciplinesError));
            OnPropertyChanged(nameof(IsDisciplinesEmpty));
        }
    }

    [RelayCommand]
    private void ShowProfile()
    {
        IsScheduleVisible = false;
        IsDisciplinesVisible = false;
        IsProfileVisible = true;
        CurrentPage = null;
        CurrentSection = "Профиль";
    }

    [RelayCommand]
    private void TogglePane() => IsPaneOpen = !IsPaneOpen;

    // --- Сообщения методисту ---

    [RelayCommand]
    private void OpenMessages()
    {
        IsMessagesOpen = true;
        _ = LoadMessagesAsync();
    }

    [RelayCommand]
    private void CloseMessages() => IsMessagesOpen = false;

    private async Task LoadMessagesAsync()
    {
        IsNotesLoading = true;
        NotesError = null;
        NotesStatus = null;
        OnPropertyChanged(nameof(HasNotesError));
        OnPropertyChanged(nameof(HasNotesStatus));

        try
        {
            if (NoteRecipients.Count == 0)
            {
                var recipients = await _api.GetNoteRecipientsAsync() ?? new List<NoteRecipientDto>();
                NoteRecipients = new ObservableCollection<NoteRecipientDto>(recipients);
                SelectedNoteRecipient = NoteRecipients.FirstOrDefault();
            }

            var sent = await _api.GetSentNotesAsync() ?? new List<NoteDto>();
            SentNotes = new ObservableCollection<NoteDto>(sent);
        }
        catch
        {
            NotesError = "Не удалось загрузить сообщения. Проверьте подключение к API.";
        }
        finally
        {
            IsNotesLoading = false;
            OnPropertyChanged(nameof(HasNotesError));
            OnPropertyChanged(nameof(HasSentNotes));
            OnPropertyChanged(nameof(CanSendNote));
        }
    }

    [RelayCommand]
    private async Task SendNoteAsync()
    {
        if (SelectedNoteRecipient is null)
        {
            NotesError = "Выберите методиста.";
            OnPropertyChanged(nameof(HasNotesError));
            return;
        }

        if (string.IsNullOrWhiteSpace(NoteText))
        {
            NotesError = "Введите текст сообщения.";
            OnPropertyChanged(nameof(HasNotesError));
            return;
        }

        IsNotesLoading = true;
        NotesError = null;
        NotesStatus = null;

        try
        {
            var result = await _api.SendNoteAsync(SelectedNoteRecipient.Id, NoteText.Trim());
            if (!result.Success)
            {
                NotesError = result.Error ?? "Не удалось отправить сообщение.";
                return;
            }

            NoteText = string.Empty;
            NotesStatus = "Сообщение отправлено методисту.";
            var sent = await _api.GetSentNotesAsync() ?? new List<NoteDto>();
            SentNotes = new ObservableCollection<NoteDto>(sent);
        }
        catch
        {
            NotesError = "Не удалось отправить сообщение. Проверьте подключение к API.";
        }
        finally
        {
            IsNotesLoading = false;
            OnPropertyChanged(nameof(HasNotesError));
            OnPropertyChanged(nameof(HasNotesStatus));
            OnPropertyChanged(nameof(HasSentNotes));
            OnPropertyChanged(nameof(CanSendNote));
        }
    }

    partial void OnNoteTextChanged(string value) => OnPropertyChanged(nameof(CanSendNote));

    partial void OnSelectedNoteRecipientChanged(NoteRecipientDto? value) =>
        OnPropertyChanged(nameof(CanSendNote));

    [RelayCommand]
    private async Task LogoutAsync() => await _logout();

    partial void OnSelectedDayChanged(TeacherDayTabViewModel? value)
    {
        if (_suppressReload || value is null)
            return;

        RebuildLessons();
    }

    partial void OnSelectedDateChanged(DateTimeOffset? value)
    {
        UpdateDateHeader();

        if (_suppressReload)
            return;

        var date = value?.Date ?? DateTime.Today;
        if (StartOfWeek(date) != _weekStart)
            _ = InitializeAsync();
        else
            RebuildWeek(IsoDayOfWeek(date));
    }

    partial void OnSelectedSemesterChanged(int value)
    {
        if (_suppressReload)
            return;

        _ = InitializeAsync();
    }

    partial void OnErrorMessageChanged(string? value) =>
        OnPropertyChanged(nameof(HasError));

    partial void OnTeacherDisciplineLineChanged(string value) =>
        OnPropertyChanged(nameof(HasDisciplines));

    partial void OnLessonsThisWeekChanged(int value) =>
        OnPropertyChanged(nameof(WeekSummary));

    partial void OnHoursThisWeekChanged(double value)
    {
        OnPropertyChanged(nameof(HoursThisWeekText));
        OnPropertyChanged(nameof(WeekSummary));
    }

    private void SetError(string? message)
    {
        ErrorMessage = message;
        OnPropertyChanged(nameof(HasError));
    }

    private static DateTime StartOfWeek(DateTime date)
    {
        var offset = ((int)date.DayOfWeek + 6) % 7; // понедельник = 0
        return date.Date.AddDays(-offset);
    }

    private static DateTime? ParseWeekStart(string? value) =>
        DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var parsed)
            ? StartOfWeek(parsed)
            : null;

    private static int TodayStudyDay()
    {
        var iso = ((int)DateTime.Today.DayOfWeek + 6) % 7 + 1;
        return iso is >= FirstStudyDay and <= LastStudyDay ? iso : FirstStudyDay;
    }

    private static int IsoDayOfWeek(DateTime date)
    {
        var iso = ((int)date.DayOfWeek + 6) % 7 + 1;
        return iso is >= FirstStudyDay and <= LastStudyDay ? iso : FirstStudyDay;
    }

    private void UpdateDateHeader()
    {
        var date = SelectedDate?.Date ?? DateTime.Today;
        var text = date.ToString("dddd, d MMMM yyyy", RuCulture);
        var header = Capitalize(text);
        DateHeader = date.Date == DateTime.Today ? $"{header} · сегодня" : header;
    }

    private static int CurrentSemester()
    {
        var month = DateTime.Today.Month;
        return month is >= 9 or <= 1 ? 1 : 2;
    }

    private static string FormatWeekLabel(DateTime weekStart)
    {
        var end = weekStart.AddDays(LastStudyDay - FirstStudyDay);
        return weekStart.Year == end.Year
            ? $"{weekStart.ToString("d MMMM", RuCulture)} — {end.ToString("d MMMM", RuCulture)}, {end.Year}"
            : $"{weekStart.ToString("d MMMM yyyy", RuCulture)} — {end.ToString("d MMMM yyyy", RuCulture)}";
    }

    private static string ShortDayName(int dayOfWeek) => dayOfWeek switch
    {
        1 => "Пн",
        2 => "Вт",
        3 => "Ср",
        4 => "Чт",
        5 => "Пт",
        6 => "Сб",
        _ => "Вс"
    };

    private static string FullDayName(int dayOfWeek) => dayOfWeek switch
    {
        1 => "Понедельник",
        2 => "Вторник",
        3 => "Среда",
        4 => "Четверг",
        5 => "Пятница",
        6 => "Суббота",
        _ => "Воскресенье"
    };

    private static string FormatHours(double hours) =>
        hours == Math.Floor(hours)
            ? hours.ToString("0", RuCulture)
            : hours.ToString("0.#", RuCulture);

    private static string BuildInitials(string fullName)
    {
        var parts = fullName
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (parts.Length == 0)
            return "ПР";

        var first = parts[0][0];
        var second = parts.Length > 1 ? parts[1][0] : ' ';
        return second == ' ' ? $"{first}" : $"{first}{second}".ToUpperInvariant();
    }

    private static string Capitalize(string text) =>
        string.IsNullOrEmpty(text) ? text : char.ToUpper(text[0], RuCulture) + text[1..];

    private static string Plural(int count, string one, string few, string many)
    {
        var mod100 = Math.Abs(count) % 100;
        if (mod100 is >= 11 and <= 14)
            return many;

        return (Math.Abs(count) % 10) switch
        {
            1 => one,
            2 or 3 or 4 => few,
            _ => many
        };
    }
}

/// <summary>Карточка дня в верхней ленте недели.</summary>
public sealed class TeacherDayTabViewModel
{
    public int DayOfWeek { get; init; }
    public DateTime Date { get; init; }
    public string ShortTitle { get; init; } = string.Empty;
    public string DateText { get; init; } = string.Empty;
    public int LessonCount { get; init; }
    public bool IsToday { get; init; }

    public string CountLabel => LessonCount == 1
        ? "1 пара"
        : $"{LessonCount} " +
          ((LessonCount % 10 is 2 or 3 or 4) && LessonCount % 100 is not (>= 12 and <= 14)
              ? "пары"
              : "пар");
}

/// <summary>Урок в дневном списке преподавателя.</summary>
public sealed class TeacherLessonCardViewModel
{
    public ScheduleEntryDto Entry { get; init; } = new();
    public bool IsCurrent { get; init; }

    public string TimeStart => Entry.TimeStart;
    public string TimeEnd => Entry.TimeEnd;
    public string Discipline => Entry.IsSpecial
        ? $"{Entry.Letter} · {Entry.SpecialLabel}".Trim(' ', '·')
        : Entry.Discipline;
    public string GroupLabel =>
        string.IsNullOrWhiteSpace(Entry.GroupNumber) ? string.Empty : $"Группа {Entry.GroupNumber}";

    public string CabinetLabel =>
        string.IsNullOrWhiteSpace(Entry.Cabinet) ? string.Empty : $"Ауд. {Entry.Cabinet}";

    public string LocationText
    {
        get
        {
            var parts = new[] { CabinetLabel, Entry.CorpusName }
                .Where(part => !string.IsNullOrWhiteSpace(part));
            return string.Join(" · ", parts);
        }
    }

    public string PairLabel => Entry.LessonNumber > 0 ? $"{Entry.LessonNumber} пара" : string.Empty;
    public string NumberText => Entry.LessonNumber > 0 ? Entry.LessonNumber.ToString() : string.Empty;
    public string TimeRange => string.IsNullOrWhiteSpace(Entry.TimeEnd)
        ? Entry.TimeStart
        : $"{Entry.TimeStart}–{Entry.TimeEnd}";
    public bool HasStatus => IsCurrent || IsReplacement;
    public bool IsReplacement => Entry.IsReplacement;
    public string StatusText => IsReplacement
        ? $"Замена: {Entry.ReplacementTeacher}"
        : IsCurrent ? "Идёт сейчас" : string.Empty;
    public string AssistantLine => Entry.AssistantLine;
    public bool HasAssistants => Entry.Assistants.Count > 0;
    public bool HasSpecialStaff => Entry.IsSpecial &&
                                   (!string.IsNullOrWhiteSpace(Entry.Teacher) ||
                                    Entry.Assistants.Count > 0);
    public string SpecialStaffLine
    {
        get
        {
            if (!Entry.IsSpecial)
                return string.Empty;
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(Entry.Teacher))
                parts.Add($"Преподаватель: {Entry.Teacher}");
            if (Entry.Assistants.Count > 0)
                parts.Add(Entry.AssistantLine);
            return string.Join(" · ", parts);
        }
    }
    // M18: урок-замена выделяется цветом «Изменено» (#D98032).
    public string Background => IsReplacement ? "#FFF3E6" : IsCurrent ? "#E7F4F0" : "#FFFFFF";
    public string BorderBrush => IsReplacement ? "#D98032" : IsCurrent ? "#0F7A6C" : "#E2ECE9";
    public string AccentBrush => IsReplacement ? "#D98032" : IsCurrent ? "#0F7A6C" : "#C7D9D4";
    public string StatusBackground => IsReplacement ? "#FBE3CC" : "#BFE5DA";
    public string StatusForeground => IsReplacement ? "#9A5518" : "#0B5F54";
}

/// <summary>Столбик загруженности дня в блоке статистики.</summary>
public sealed class TeacherDayLoadViewModel
{
    public int DayOfWeek { get; init; }
    public string ShortTitle { get; init; } = string.Empty;
    public int LessonCount { get; init; }
    public bool IsSelected { get; init; }
    public double BarHeight { get; init; }

    public string Background => IsSelected ? "#0F7A6C" : "#C7D2D5";
}
