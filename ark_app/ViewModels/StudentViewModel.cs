using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ark_app.Models;
using ark_app.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ark_app.ViewModels;

/// <summary>
/// Экран общего расписания. Показывает один день в виде сетки
/// «группы × уроки» с номерами уроков и звонками слева.
/// </summary>
public partial class StudentViewModel : ObservableObject
{
    private readonly IApiClient _api;
    private readonly Func<Task>? _onExit;
    private readonly Func<byte[], string, Task<bool>>? _saveFileAsync;

    private CorpusScheduleDto? _dayData;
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
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _isScheduleEmpty;
    [ObservableProperty] private string? _errorMessage;

    [ObservableProperty] private ObservableCollection<GroupHeaderViewModel> _groupHeaders = new();
    [ObservableProperty] private ObservableCollection<ScheduleRowViewModel> _dayRows = new();
    [ObservableProperty] private int _groupColumnCount;

    [ObservableProperty] private bool _isGuest;
    [ObservableProperty] private string _accountTitle = string.Empty;
    [ObservableProperty] private string _accountActionText = string.Empty;

    // Правка 5: состояние выгрузки PDF.
    [ObservableProperty] private bool _isDownloadingPdf;
    [ObservableProperty] private string? _pdfErrorMessage;
    [ObservableProperty] private string _pdfStatusMessage = string.Empty;

    private static readonly CultureInfo RuCulture = CultureInfo.GetCultureInfo("ru-RU");

    public string WorkspaceTitle => "КМЖТ";
    public string AcademicYear => "2026 / 27 учебный год";
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool CanGoBack => IsGuest && _onExit is not null;
    public bool IsConnected => !HasError;
    public int GroupColumnCountSafe => Math.Max(1, GroupColumnCount);
    public string FilterDateText =>
        (SelectedDate?.Date ?? DateTime.Today).ToString("d MMMM yyyy", RuCulture);

    public bool HasPdfError => !string.IsNullOrWhiteSpace(PdfErrorMessage);
    public bool HasPdfStatus => !string.IsNullOrWhiteSpace(PdfStatusMessage);
    public bool CanDownloadPdf => !IsDownloadingPdf && SelectedCorpus is not null;
    public string PdfButtonText => IsDownloadingPdf ? "Формируем PDF…" : "Скачать PDF";

    /// <summary>
    /// Колбэк сохранения файла, который выставляет View через StorageProvider
    /// (SaveFilePicker). Возвращает true, если пользователь сохранил файл.
    /// </summary>
    public Func<byte[], string, Task<bool>>? SaveFileAsync { get; set; }

    /// <summary>Последний полученный PDF (используется для проверки и отладки).</summary>
    public byte[]? LastDownloadedPdf { get; private set; }
    public string LastDownloadedPdfName { get; private set; } = string.Empty;

    /// <summary>Завершение начальной загрузки (нужно тестам).</summary>
    internal Task InitializationTask { get; }

    public StudentViewModel(
        IApiClient api,
        Func<Task>? onExit = null,
        Func<byte[], string, Task<bool>>? saveFileAsync = null)
    {
        _api = api;
        _onExit = onExit;
        _saveFileAsync = saveFileAsync;

        IsGuest = !api.IsAuthenticated;
        AccountTitle = IsGuest ? "Без авторизации" : "Студент";
        AccountActionText = IsGuest ? "Войти в аккаунт" : "Выйти";

        UpdateDateHeader();
        CurrentTimeText = $"Сейчас {DateTime.Now:HH:mm}";
        UpdatedText = $"Обновлено сегодня в {DateTime.Now:HH:mm}";

        InitializationTask = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        // API и клиент могут стартовать одновременно: первые запросы иногда
        // приходят раньше, чем сервер готов. Делаем несколько попыток, чтобы
        // не показывать ложную ошибку подключения.
        for (var attempt = 1; attempt <= 3; attempt++)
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

                return;
            }
            catch when (attempt < 3)
            {
                await Task.Delay(400 * attempt);
            }
            catch
            {
                SetError("Не удалось загрузить расписание. Проверьте подключение к API.");
                IsScheduleEmpty = true;
                return;
            }
        }
    }

    private async Task LoadCorpusAsync(int corpusId)
    {
        await LoadGroupsAsync(corpusId);
        await LoadDayAsync();
    }

    private async Task LoadGroupsAsync(int corpusId)
    {
        var groups = await _api.GetGroupsAsync(corpusId);
        var available = groups ?? new List<GroupDto>();

        // Нулевая группа — режим «Все группы»: сетка показывает все
        // подразделения выбранного корпуса.
        var all = new GroupDto { Id = 0, NumberGroup = "Все группы" };
        Groups = new ObservableCollection<GroupDto>(new[] { all }.Concat(available));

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

    private void RebuildDayRows()
    {
        var allGroups = _dayData?.Groups ?? new List<CorpusScheduleGroupDto>();

        var filtered = allGroups.AsEnumerable();

        // Фильтр по выбранной группе (0 = все группы).
        if (SelectedGroup is { Id: > 0 })
            filtered = filtered.Where(g => g.GroupId == SelectedGroup.Id);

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

        var rows = new List<ScheduleRowViewModel>();
        foreach (var lesson in (_dayData?.Lessons ?? new List<ScheduleLessonDto>())
                     .Where(l => l.Number is >= 1 and <= 8)
                     .OrderBy(l => l.Number))
        {
            var cells = groups.Select(g =>
            {
                var entries = g.Entries
                    .Where(e => e.LessonNumber == lesson.Number)
                    .OrderBy(e => e.SubgroupNumber)
                    .ThenBy(e => e.Id)
                    .ToList();
                var isCurrent = entries.Any(IsCurrentEntry);
                var isReplacement = entries.Any(e => e.IsReplacement);
                return new ScheduleCellViewModel
                {
                    Entry = entries.FirstOrDefault(),
                    Entries = entries,
                    IsCurrent = isCurrent,
                    // M18: заменённый урок выделяется цветом «Изменено» (#D98032).
                    Background = isReplacement
                        ? "#FFF3E6"
                        : isCurrent ? "#E7F4F0" : "#FFFFFF",
                    BorderBrush = isReplacement
                        ? "#D98032"
                        : isCurrent ? "#B9DED5" : "#E2ECE9"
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

    private static int IsoDayOfWeek(DateTime date) => ((int)date.DayOfWeek + 6) % 7 + 1;

    partial void OnSelectedCorpusChanged(CorpusDto? value)
    {
        OnPropertyChanged(nameof(CanDownloadPdf));

        if (_suppressReload || value is null)
            return;

        _ = LoadCorpusAsync(value.Id);
    }

    partial void OnIsDownloadingPdfChanged(bool value)
    {
        OnPropertyChanged(nameof(CanDownloadPdf));
        OnPropertyChanged(nameof(PdfButtonText));
    }

    partial void OnPdfErrorMessageChanged(string? value) =>
        OnPropertyChanged(nameof(HasPdfError));

    partial void OnPdfStatusMessageChanged(string value) =>
        OnPropertyChanged(nameof(HasPdfStatus));

    partial void OnSelectedGroupChanged(GroupDto? value)
    {
        if (_suppressReload)
            return;

        RebuildDayRows();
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

        _ = LoadDayAsync();
    }

    partial void OnSearchTextChanged(string value) => RebuildDayRows();

    partial void OnIsScheduleEmptyChanged(bool value) =>
        OnPropertyChanged(nameof(IsConnected));

    partial void OnErrorMessageChanged(string? value) =>
        OnPropertyChanged(nameof(IsConnected));

    [RelayCommand]
    private void PreviousDay() => SelectedDate = (SelectedDate ?? DateTimeOffset.Now).AddDays(-1);

    [RelayCommand]
    private void NextDay() => SelectedDate = (SelectedDate ?? DateTimeOffset.Now).AddDays(1);

    [RelayCommand]
    private void Today() => SelectedDate = DateTimeOffset.Now.Date;

    [RelayCommand]
    private async Task RefreshAsync() => await LoadDayAsync();

    [RelayCommand]
    private async Task AccountActionAsync()
    {
        if (_onExit is not null)
            await _onExit();
    }

    [RelayCommand]
    private async Task BackAsync()
    {
        if (_onExit is not null)
            await _onExit();
    }

    /// <summary>
    /// Правка 5: скачивает PDF расписания на выбранный день для выбранного
    /// корпуса и группы (или всех групп корпуса) и передаёт его на сохранение.
    /// </summary>
    [RelayCommand]
    private async Task DownloadPdfAsync()
    {
        if (IsDownloadingPdf)
            return;

        if (SelectedCorpus is null)
        {
            PdfErrorMessage = "Выберите отделение для выгрузки расписания.";
            PdfStatusMessage = string.Empty;
            return;
        }

        IsDownloadingPdf = true;
        PdfErrorMessage = null;
        PdfStatusMessage = string.Empty;

        try
        {
            var date = (SelectedDate ?? DateTimeOffset.Now).Date;
            var groupId = SelectedGroup is { Id: > 0 } ? SelectedGroup.Id : (int?)null;
            var groupNumber = groupId.HasValue ? SelectedGroup?.NumberGroup : null;

            var result = await _api.DownloadSchedulePdfAsync(
                SelectedCorpus.Id,
                date,
                groupId);

            if (!result.Success || result.Content is null || result.Content.Length == 0)
            {
                PdfErrorMessage = string.IsNullOrWhiteSpace(result.Error)
                    ? "Не удалось сформировать PDF расписания."
                    : result.Error;
                return;
            }

            LastDownloadedPdf = result.Content;
            LastDownloadedPdfName = BuildPdfFileName(date, groupNumber);

            var save = SaveFileAsync ?? _saveFileAsync;
            if (save is not null)
            {
                var saved = await save(result.Content, LastDownloadedPdfName);
                PdfStatusMessage = saved
                    ? $"PDF сохранён: {LastDownloadedPdfName}"
                    : "Сохранение файла отменено.";
            }
            else
            {
                PdfStatusMessage = $"PDF сформирован: {LastDownloadedPdfName}";
            }
        }
        catch (Exception ex)
        {
            PdfErrorMessage = $"Не удалось скачать PDF: {ex.Message}";
        }
        finally
        {
            IsDownloadingPdf = false;
        }
    }

    /// <summary>
    /// Осмысленное имя файла: «расписание-2026-12-26.pdf» для всех групп
    /// и «расписание-101-2026-12-26.pdf» для выбранной группы.
    /// </summary>
    public static string BuildPdfFileName(DateTime date, string? groupNumber = null)
    {
        var datePart = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var groupPart = SanitizeFileNamePart(groupNumber);
        return string.IsNullOrWhiteSpace(groupPart)
            ? $"расписание-{datePart}.pdf"
            : $"расписание-{groupPart}-{datePart}.pdf";
    }

    private static string SanitizeFileNamePart(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var invalid = Path.GetInvalidFileNameChars();
        var chars = value.Trim()
            .Select(c => invalid.Contains(c) || char.IsWhiteSpace(c) ? '-' : c)
            .ToArray();
        return new string(chars).Trim('-');
    }

    private void SetError(string? message)
    {
        ErrorMessage = message;
        OnPropertyChanged(nameof(HasError));
        OnPropertyChanged(nameof(IsConnected));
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
    public IReadOnlyList<ScheduleEntryDto> Entries { get; init; } = Array.Empty<ScheduleEntryDto>();

    private IReadOnlyList<ScheduleEntryDto> EffectiveEntries =>
        Entries.Count > 0
            ? Entries
            : Entry is null ? Array.Empty<ScheduleEntryDto>() : new[] { Entry };

    private IReadOnlyList<ScheduleCellEntryViewModel>? _entryLines;

    public IReadOnlyList<ScheduleCellEntryViewModel> EntryLines =>
        _entryLines ??= EffectiveEntries.Select(e => new ScheduleCellEntryViewModel(e)).ToList();

    public bool IsCurrent { get; init; }
    private string? _background;
    private string? _borderBrush;
    public string Background
    {
        get => _background ?? (IsReplacement ? "#FFF3E6" : IsCurrent ? "#E7F4F0" : "#FFFFFF");
        init => _background = value;
    }
    public string BorderBrush
    {
        get => _borderBrush ?? (IsReplacement ? "#D98032" : IsCurrent ? "#B9DED5" : "#E2ECE9");
        init => _borderBrush = value;
    }

    public bool HasEntry => EffectiveEntries.Count > 0;
    public bool HasMultipleEntries => EffectiveEntries.Count > 1;
    public bool IsReplacement => EffectiveEntries.Any(e => e.IsReplacement);
    public string Discipline => Entry?.Discipline ?? EffectiveEntries.FirstOrDefault()?.Discipline ?? string.Empty;
    public string Teacher => Entry?.DisplayTeacher ?? EffectiveEntries.FirstOrDefault()?.DisplayTeacher ?? string.Empty;
    public string CabinetLabel => Entry?.CabinetLabel ?? EffectiveEntries.FirstOrDefault()?.CabinetLabel ?? string.Empty;
    public string EmptyText => "Нет занятий";
}

public sealed class ScheduleCellEntryViewModel
{
    public const string ReplacementColor = "#D98032";

    public ScheduleCellEntryViewModel(ScheduleEntryDto entry) => Entry = entry;

    public ScheduleEntryDto Entry { get; }
    public string Discipline => Entry.DisciplineWithSubgroup;
    public string Teacher => Entry.DisplayTeacher;
    public bool IsReplacement => Entry.IsReplacement;
    public string TeacherBrush => Entry.IsReplacement ? ReplacementColor : "#6B7B78";
    public string AssistantLine => Entry.AssistantLine;
    public bool HasAssistants => Entry.Assistants.Count > 0;
    public string CabinetLabel => Entry.CabinetLabel;
    public bool HasSubgroup => Entry.HasSubgroup;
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
    public bool IsReplacement => Entry?.IsReplacement == true;
    public string Discipline => Entry?.Discipline ?? string.Empty;
    public string Teacher => Entry?.DisplayTeacher ?? string.Empty;
    public string AssistantLine => Entry?.AssistantLine ?? string.Empty;
    public bool HasAssistants => Entry is { Assistants.Count: > 0 };
    public string CabinetLabel => Entry?.CabinetLabel ?? string.Empty;
    public string GroupNumber => Entry?.GroupNumber ?? string.Empty;
}
