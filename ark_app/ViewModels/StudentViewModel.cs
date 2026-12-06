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
/// Экран общего расписания. Дневной режим показывает сетку «группы × уроки»
/// (как на макете), недельный — «дни × уроки» выбранной группы.
/// </summary>
public partial class StudentViewModel : ObservableObject
{
    private readonly IApiClient _api;
    private readonly Func<Task>? _onExit;

    private CorpusScheduleDto? _dayData;
    private GroupScheduleDto? _weekData;
    private bool _suppressReload;

    [ObservableProperty] private ObservableCollection<CorpusDto> _corpuses = new();
    [ObservableProperty] private CorpusDto? _selectedCorpus;

    [ObservableProperty] private ObservableCollection<GroupDto> _groups = new();
    [ObservableProperty] private GroupDto? _selectedGroup;

    [ObservableProperty] private DateTimeOffset? _selectedDate = DateTimeOffset.Now.Date;

    [ObservableProperty] private string _dateHeader = string.Empty;
    [ObservableProperty] private string _currentTimeText = string.Empty;
    [ObservableProperty] private string _summaryText = string.Empty;
    [ObservableProperty] private string _updatedText = string.Empty;

    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private bool _isWeekView;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _isScheduleEmpty;
    [ObservableProperty] private string? _errorMessage;

    [ObservableProperty] private ObservableCollection<GroupHeaderViewModel> _groupHeaders = new();
    [ObservableProperty] private ObservableCollection<ScheduleRowViewModel> _dayRows = new();
    [ObservableProperty] private int _groupColumnCount;

    [ObservableProperty] private ObservableCollection<WeekDayHeaderViewModel> _weekDayHeaders = new();
    [ObservableProperty] private ObservableCollection<WeekRowViewModel> _weekRows = new();
    [ObservableProperty] private bool _isWeekEmpty;

    [ObservableProperty] private bool _isGuest;
    [ObservableProperty] private string _accountTitle = string.Empty;
    [ObservableProperty] private string _accountActionText = string.Empty;

    private static readonly CultureInfo RuCulture = CultureInfo.GetCultureInfo("ru-RU");

    public string WorkspaceTitle => "КМЖТ";
    public string AcademicYear => "2026 / 27 учебный год";
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public int GroupColumnCountSafe => Math.Max(1, GroupColumnCount);
    public string FilterDateText =>
        (SelectedDate?.Date ?? DateTime.Today).ToString("d MMMM yyyy", RuCulture);

    public StudentViewModel(IApiClient api, Func<Task>? onExit = null)
    {
        _api = api;
        _onExit = onExit;

        IsGuest = !api.IsAuthenticated;
        AccountTitle = IsGuest ? "Без авторизации" : "Студент";
        AccountActionText = IsGuest ? "Войти в аккаунт" : "Выйти";

        UpdateDateHeader();
        CurrentTimeText = $"Сейчас {DateTime.Now:HH:mm}";
        UpdatedText = $"Обновлено сегодня в {DateTime.Now:HH:mm}";

        _ = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        try
        {
            var corpuses = await _api.GetCorpusesAsync();
            Corpuses = new ObservableCollection<CorpusDto>(corpuses ?? new List<CorpusDto>());

            _suppressReload = true;
            SelectedCorpus = Corpuses.FirstOrDefault();
            _suppressReload = false;

            if (SelectedCorpus is not null)
            {
                await LoadGroupsAsync(SelectedCorpus.Id);
                await LoadDayAsync();
            }
        }
        catch
        {
            SetError("Не удалось загрузить расписание. Проверьте подключение к API.");
            IsScheduleEmpty = true;
        }
    }

    private async Task LoadCorpusAsync(int corpusId)
    {
        await LoadGroupsAsync(corpusId);
        await LoadDayAsync();

        if (IsWeekView)
            await LoadWeekAsync();
    }

    private async Task LoadGroupsAsync(int corpusId)
    {
        var groups = await _api.GetGroupsAsync(corpusId);
        Groups = new ObservableCollection<GroupDto>(groups ?? new List<GroupDto>());

        _suppressReload = true;
        SelectedGroup = Groups.FirstOrDefault();
        _suppressReload = false;
    }

    private async Task LoadDayAsync()
    {
        if (SelectedCorpus is null)
            return;

        IsLoading = true;
        SetError(null);

        try
        {
            var date = SelectedDate?.Date ?? DateTime.Today;
            _dayData = await _api.GetCorpusScheduleAsync(SelectedCorpus.Id, date);
            UpdatedText = $"Обновлено сегодня в {DateTime.Now:HH:mm}";
            RebuildDayRows();
        }
        catch
        {
            _dayData = null;
            DayRows = new ObservableCollection<ScheduleRowViewModel>();
            GroupHeaders = new ObservableCollection<GroupHeaderViewModel>();
            GroupColumnCount = 0;
            IsScheduleEmpty = true;
            SummaryText = string.Empty;
            SetError("Не удалось загрузить расписание.");
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task LoadWeekAsync()
    {
        if (SelectedGroup is null)
        {
            WeekRows = new ObservableCollection<WeekRowViewModel>();
            WeekDayHeaders = new ObservableCollection<WeekDayHeaderViewModel>();
            IsWeekEmpty = true;
            return;
        }

        IsLoading = true;
        SetError(null);

        try
        {
            var date = SelectedDate?.Date ?? DateTime.Today;
            _weekData = await _api.GetGroupScheduleAsync(SelectedGroup.Id, date);
            RebuildWeekRows();
        }
        catch
        {
            _weekData = null;
            WeekRows = new ObservableCollection<WeekRowViewModel>();
            WeekDayHeaders = new ObservableCollection<WeekDayHeaderViewModel>();
            IsWeekEmpty = true;
            SetError("Не удалось загрузить неделю.");
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void RebuildDayRows()
    {
        var allGroups = _dayData?.Groups ?? new List<CorpusScheduleGroupDto>();

        var filtered = allGroups.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            filtered = filtered.Where(g =>
                g.NumberGroup.Contains(SearchText.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        var groups = filtered.ToList();
        var headers = groups.Select(g => new GroupHeaderViewModel
        {
            GroupId = g.GroupId,
            NumberGroup = g.NumberGroup,
            CourseName = g.CourseName
        }).ToList();

        GroupHeaders = new ObservableCollection<GroupHeaderViewModel>(headers);
        GroupColumnCount = headers.Count;

        var maxLesson = groups
            .SelectMany(g => g.Entries)
            .Select(e => e.LessonNumber)
            .DefaultIfEmpty(0)
            .Max();

        var rows = new List<ScheduleRowViewModel>();
        foreach (var lesson in (_dayData?.Lessons ?? new List<ScheduleLessonDto>())
                     .Where(l => maxLesson > 0 && l.Number <= maxLesson)
                     .OrderBy(l => l.Number))
        {
            var cells = groups.Select(g =>
            {
                var entry = g.Entries.FirstOrDefault(e => e.LessonNumber == lesson.Number);
                return new ScheduleCellViewModel
                {
                    Entry = entry,
                    IsCurrent = IsCurrentEntry(entry),
                    Background = IsCurrentEntry(entry) ? "#E7F4F0" : "#FFFFFF",
                    BorderBrush = IsCurrentEntry(entry) ? "#B9DED5" : "#E2ECE9"
                };
            }).ToList();

            rows.Add(new ScheduleRowViewModel
            {
                LessonNumber = lesson.Number,
                TimeRange = lesson.TimeRange,
                Cells = cells,
                GroupColumnCount = headers.Count
            });
        }

        DayRows = new ObservableCollection<ScheduleRowViewModel>(rows);
        IsScheduleEmpty = rows.Count == 0 || headers.Count == 0;

        var activeGroups = groups.Count(g => g.Entries.Count > 0);
        var lessonCount = groups
            .SelectMany(g => g.Entries)
            .Select(e => e.LessonNumber)
            .Distinct()
            .Count();
        SummaryText = $"{activeGroups} групп · {lessonCount} уроков";
    }

    private void RebuildWeekRows()
    {
        if (_weekData is null)
            return;

        WeekDayHeaders = new ObservableCollection<WeekDayHeaderViewModel>(
            _weekData.Days.Select(d => new WeekDayHeaderViewModel
            {
                DayOfWeek = d.DayOfWeek,
                Title = ShortDayName(d.DayOfWeek),
                DateText = FormatShortDate(d.Date)
            }));

        var maxLesson = _weekData.Days
            .SelectMany(d => d.Entries)
            .Select(e => e.LessonNumber)
            .DefaultIfEmpty(0)
            .Max();

        var rows = new List<WeekRowViewModel>();
        foreach (var lesson in _weekData.Lessons
                     .Where(l => maxLesson > 0 && l.Number <= maxLesson)
                     .OrderBy(l => l.Number))
        {
            var cells = _weekData.Days.Select(day =>
            {
                var entry = day.Entries.FirstOrDefault(e => e.LessonNumber == lesson.Number);
                return new WeekCellViewModel
                {
                    Entry = entry,
                    Background = IsCurrentEntry(entry) ? "#E7F4F0" : "#FFFFFF",
                    BorderBrush = IsCurrentEntry(entry) ? "#B9DED5" : "#E2ECE9"
                };
            }).ToList();

            rows.Add(new WeekRowViewModel
            {
                LessonNumber = lesson.Number,
                TimeRange = lesson.TimeRange,
                Cells = cells
            });
        }

        WeekRows = new ObservableCollection<WeekRowViewModel>(rows);
        IsWeekEmpty = rows.Count == 0;
    }

    private bool IsCurrentEntry(ScheduleEntryDto? entry)
    {
        if (entry is null)
            return false;

        var date = SelectedDate?.Date ?? DateTime.Today;
        if (date != DateTime.Today || entry.DayOfWeek != IsoDayOfWeek(DateTime.Today))
            return false;

        if (!TimeOnly.TryParseExact(entry.TimeStart, "HH:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var start) ||
            !TimeOnly.TryParseExact(entry.TimeEnd, "HH:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var end))
            return false;

        var now = TimeOnly.FromDateTime(DateTime.Now);
        return now >= start && now <= end;
    }

    private void UpdateDateHeader()
    {
        var date = SelectedDate?.Date ?? DateTime.Today;
        var culture = new CultureInfo("ru-RU");
        var text = date.ToString("dddd, d MMMM", culture);
        DateHeader = char.ToUpper(text[0], culture) + text[1..];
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

    private static int IsoDayOfWeek(DateTime date) => ((int)date.DayOfWeek + 6) % 7 + 1;

    private static string FormatShortDate(string date) =>
        DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed.ToString("dd.MM", CultureInfo.InvariantCulture)
            : date;

    partial void OnSelectedCorpusChanged(CorpusDto? value)
    {
        if (_suppressReload || value is null)
            return;

        _ = LoadCorpusAsync(value.Id);
    }

    partial void OnSelectedGroupChanged(GroupDto? value)
    {
        if (_suppressReload || !IsWeekView)
            return;

        _ = LoadWeekAsync();
    }

    partial void OnGroupColumnCountChanged(int value) =>
        OnPropertyChanged(nameof(GroupColumnCountSafe));

    partial void OnSelectedDateChanged(DateTimeOffset? value)
    {
        UpdateDateHeader();
        OnPropertyChanged(nameof(FilterDateText));
        CurrentTimeText = $"Сейчас {DateTime.Now:HH:mm}";

        if (_suppressReload)
            return;

        if (IsWeekView)
            _ = LoadWeekAsync();
        else
            _ = LoadDayAsync();
    }

    partial void OnSearchTextChanged(string value)
    {
        if (!IsWeekView)
            RebuildDayRows();
    }

    partial void OnIsWeekViewChanged(bool value)
    {
        if (value)
            _ = LoadWeekAsync();
        else
            RebuildDayRows();
    }

    [RelayCommand]
    private void PreviousDay() => SelectedDate = (SelectedDate ?? DateTimeOffset.Now).AddDays(-1);

    [RelayCommand]
    private void NextDay() => SelectedDate = (SelectedDate ?? DateTimeOffset.Now).AddDays(1);

    [RelayCommand]
    private void Today() => SelectedDate = DateTimeOffset.Now.Date;

    [RelayCommand]
    private void ShowDay() => IsWeekView = false;

    [RelayCommand]
    private void ShowWeek() => IsWeekView = true;

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (IsWeekView)
            await LoadWeekAsync();
        else
            await LoadDayAsync();
    }

    [RelayCommand]
    private async Task AccountActionAsync()
    {
        if (_onExit is not null)
            await _onExit();
    }

    private void SetError(string? message)
    {
        ErrorMessage = message;
        OnPropertyChanged(nameof(HasError));
    }
}

public sealed class GroupHeaderViewModel
{
    public int GroupId { get; init; }
    public string NumberGroup { get; init; } = string.Empty;
    public string CourseName { get; init; } = string.Empty;
}

public sealed class ScheduleRowViewModel
{
    public int LessonNumber { get; init; }
    public string TimeRange { get; init; } = string.Empty;
    public List<ScheduleCellViewModel> Cells { get; init; } = new();
    public int GroupColumnCount { get; init; }
    public int SafeColumnCount => Math.Max(1, GroupColumnCount);
}

public sealed class ScheduleCellViewModel
{
    public ScheduleEntryDto? Entry { get; init; }
    public bool IsCurrent { get; init; }
    public string Background { get; init; } = "#FFFFFF";
    public string BorderBrush { get; init; } = "#E2ECE9";

    public bool HasEntry => Entry is not null;
    public string Discipline => Entry?.Discipline ?? string.Empty;
    public string Teacher => Entry?.Teacher ?? string.Empty;
    public string CabinetLabel => Entry?.CabinetLabel ?? string.Empty;
    public string EmptyText => "Нет занятий";
}

public sealed class WeekDayHeaderViewModel
{
    public int DayOfWeek { get; init; }
    public string Title { get; init; } = string.Empty;
    public string DateText { get; init; } = string.Empty;
}

public sealed class WeekRowViewModel
{
    public int LessonNumber { get; init; }
    public string TimeRange { get; init; } = string.Empty;
    public List<WeekCellViewModel> Cells { get; init; } = new();
    public int SafeColumnCount => Math.Max(1, Cells.Count);
}

public sealed class WeekCellViewModel
{
    public ScheduleEntryDto? Entry { get; init; }
    public string Background { get; init; } = "#FFFFFF";
    public string BorderBrush { get; init; } = "#E2ECE9";

    public bool HasEntry => Entry is not null;
    public string Discipline => Entry?.Discipline ?? string.Empty;
    public string Teacher => Entry?.Teacher ?? string.Empty;
    public string CabinetLabel => Entry?.CabinetLabel ?? string.Empty;
    public string GroupNumber => Entry?.GroupNumber ?? string.Empty;
}
