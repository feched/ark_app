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
/// Редактор недельного расписания группы. Позволяет выбрать слот,
/// создать урок или изменить аудиторию/преподавателя, а также показывает
/// конфликты, которые возвращает API.
/// </summary>
public partial class ScheduleEditorViewModel : ObservableObject
{
    private readonly IApiClient _api;

    private GroupScheduleDto? _week;
    private bool _suppressReload;
    private int? _editingEntryId;

    [ObservableProperty] private ObservableCollection<CorpusDto> _corpuses = new();
    [ObservableProperty] private CorpusDto? _selectedCorpus;

    [ObservableProperty] private ObservableCollection<GroupDto> _groups = new();
    [ObservableProperty] private GroupDto? _selectedGroup;

    [ObservableProperty] private ObservableCollection<ScheduleLessonDto> _lessons = new();
    [ObservableProperty] private ScheduleLessonDto? _selectedLesson;

    [ObservableProperty] private ObservableCollection<DisciplineDto> _disciplines = new();
    [ObservableProperty] private DisciplineDto? _selectedDiscipline;

    [ObservableProperty] private ObservableCollection<TeacherDto> _teachers = new();
    [ObservableProperty] private TeacherDto? _selectedTeacher;

    [ObservableProperty] private ObservableCollection<CabinetDto> _cabinets = new();
    [ObservableProperty] private CabinetDto? _selectedCabinet;

    [ObservableProperty] private ObservableCollection<DayOption> _dayOptions = new();
    [ObservableProperty] private DayOption? _selectedDay;

    [ObservableProperty] private DateTimeOffset? _selectedDate = DateTimeOffset.Now.Date;

    [ObservableProperty] private ObservableCollection<WeekDayHeaderViewModel> _weekDayHeaders = new();
    [ObservableProperty] private ObservableCollection<ScheduleEditorRowViewModel> _rows = new();

    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _isSaving;
    [ObservableProperty] private bool _isEditorOpen;
    [ObservableProperty] private bool _isEditing;
    [ObservableProperty] private string _editorTitle = "Новый урок";
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private string? _conflictMessage;
    [ObservableProperty] private string? _statusMessage;
    [ObservableProperty] private string _weekLabel = string.Empty;

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool HasConflict => !string.IsNullOrWhiteSpace(ConflictMessage);
    public bool HasStatus => !string.IsNullOrWhiteSpace(StatusMessage);

    public ScheduleEditorViewModel(IApiClient api)
    {
        _api = api;
        DayOptions = new ObservableCollection<DayOption>(new[]
        {
            new DayOption(1, "Понедельник"),
            new DayOption(2, "Вторник"),
            new DayOption(3, "Среда"),
            new DayOption(4, "Четверг"),
            new DayOption(5, "Пятница"),
            new DayOption(6, "Суббота")
        });
        SelectedDay = DayOptions.First();
        _ = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        IsLoading = true;
        try
        {
            var corpuses = await _api.GetCorpusesAsync();
            Corpuses = new ObservableCollection<CorpusDto>(corpuses ?? new List<CorpusDto>());

            var disciplines = await _api.GetDisciplinesAsync();
            Disciplines = new ObservableCollection<DisciplineDto>(disciplines ?? new List<DisciplineDto>());
            SelectedDiscipline = Disciplines.FirstOrDefault();

            var teachers = await _api.GetTeachersAsync();
            Teachers = new ObservableCollection<TeacherDto>(teachers ?? new List<TeacherDto>());
            SelectedTeacher = Teachers.FirstOrDefault();

            _suppressReload = true;
            SelectedCorpus = Corpuses.FirstOrDefault();
            _suppressReload = false;

            if (SelectedCorpus is not null)
                await LoadCorpusAsync(SelectedCorpus.Id);
        }
        catch
        {
            SetError("Не удалось загрузить данные редактора расписания.");
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task LoadCorpusAsync(int corpusId)
    {
        IsLoading = true;
        try
        {
            var groupsTask = _api.GetGroupsAsync(corpusId);
            var lessonsTask = _api.GetLessonsAsync(corpusId);
            var cabinetsTask = _api.GetLookupCabinetsAsync(corpusId);
            await Task.WhenAll(groupsTask, lessonsTask, cabinetsTask);

            Groups = new ObservableCollection<GroupDto>(groupsTask.Result ?? new List<GroupDto>());
            Lessons = new ObservableCollection<ScheduleLessonDto>(lessonsTask.Result ?? new List<ScheduleLessonDto>());
            Cabinets = new ObservableCollection<CabinetDto>(cabinetsTask.Result ?? new List<CabinetDto>());

            _suppressReload = true;
            SelectedGroup = Groups.FirstOrDefault();
            SelectedLesson = Lessons.FirstOrDefault();
            SelectedCabinet = Cabinets.FirstOrDefault();
            _suppressReload = false;

            await LoadWeekAsync();
        }
        catch
        {
            SetError("Не удалось загрузить группы и звонки корпуса.");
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
            Rows = new ObservableCollection<ScheduleEditorRowViewModel>();
            WeekDayHeaders = new ObservableCollection<WeekDayHeaderViewModel>();
            WeekLabel = string.Empty;
            return;
        }

        IsLoading = true;
        SetError(null);
        SetConflict(null);

        try
        {
            var date = SelectedDate?.Date ?? DateTime.Today;
            _week = await _api.GetGroupScheduleAsync(SelectedGroup.Id, date);
            BuildWeek();
            SetStatus($"Расписание группы {SelectedGroup.NumberGroup} загружено.");
        }
        catch
        {
            _week = null;
            Rows = new ObservableCollection<ScheduleEditorRowViewModel>();
            WeekDayHeaders = new ObservableCollection<WeekDayHeaderViewModel>();
            SetError("Не удалось загрузить расписание группы.");
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void BuildWeek()
    {
        if (_week is null)
            return;

        WeekDayHeaders = new ObservableCollection<WeekDayHeaderViewModel>(
            _week.Days.Select(d => new WeekDayHeaderViewModel
            {
                DayOfWeek = d.DayOfWeek,
                Title = ShortDayName(d.DayOfWeek),
                DateText = FormatShort(d.Date)
            }));

        if (_week.Days.Count > 0)
        {
            var first = _week.Days.First().Date;
            var last = _week.Days.Last().Date;
            WeekLabel = $"{FormatShort(first)} — {FormatShort(last)}";
        }

        var rows = new List<ScheduleEditorRowViewModel>();
        foreach (var lesson in _week.Lessons.OrderBy(l => l.Number))
        {
            var cells = _week.Days.Select(day =>
            {
                var entry = day.Entries.FirstOrDefault(e => e.LessonNumber == lesson.Number);
                return new ScheduleEditorCellViewModel(EditCell)
                {
                    DayOfWeek = day.DayOfWeek,
                    Lesson = lesson,
                    Entry = entry
                };
            }).ToList();

            rows.Add(new ScheduleEditorRowViewModel
            {
                LessonNumber = lesson.Number,
                TimeRange = lesson.TimeRange,
                Cells = cells
            });
        }

        Rows = new ObservableCollection<ScheduleEditorRowViewModel>(rows);
    }

    private void EditCell(ScheduleEditorCellViewModel cell)
    {
        _editingEntryId = cell.Entry?.Id;

        SelectedDay = DayOptions.FirstOrDefault(d => d.DayOfWeek == cell.DayOfWeek) ?? DayOptions.First();
        SelectedLesson = Lessons.FirstOrDefault(l => l.Id == cell.Lesson.Id) ?? cell.Lesson;

        if (cell.Entry is not null)
        {
            SelectedDiscipline = Disciplines.FirstOrDefault(d => d.Id == cell.Entry.DisciplineId);
            SelectedTeacher = Teachers.FirstOrDefault(t => t.Id == cell.Entry.TeacherId);
            SelectedCabinet = Cabinets.FirstOrDefault(c => c.Id == cell.Entry.CabinetId);
            IsEditing = true;
            EditorTitle = "Редактирование урока";
        }
        else
        {
            IsEditing = false;
            EditorTitle = "Новый урок";
            SelectedDiscipline ??= Disciplines.FirstOrDefault();
            SelectedTeacher ??= Teachers.FirstOrDefault();
            SelectedCabinet ??= Cabinets.FirstOrDefault();
        }

        SetError(null);
        SetConflict(null);
        SetStatus(null);
        IsEditorOpen = true;
    }

    [RelayCommand]
    private void AddEntry()
    {
        _editingEntryId = null;
        IsEditing = false;
        EditorTitle = "Новый урок";
        SelectedDay = DayOptions.FirstOrDefault(d => d.DayOfWeek == IsoDayOfWeek(SelectedDate?.Date ?? DateTime.Today))
                      ?? DayOptions.First();
        SelectedLesson = Lessons.FirstOrDefault();
        SelectedDiscipline = Disciplines.FirstOrDefault();
        SelectedTeacher = Teachers.FirstOrDefault();
        SelectedCabinet = Cabinets.FirstOrDefault();
        SetError(null);
        SetConflict(null);
        SetStatus(null);
        IsEditorOpen = true;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (SelectedGroup is null || SelectedDay is null || SelectedLesson is null ||
            SelectedDiscipline is null || SelectedTeacher is null || SelectedCabinet is null)
        {
            SetError("Заполните все поля урока.");
            return;
        }

        IsSaving = true;
        SetError(null);
        SetConflict(null);
        SetStatus(null);

        var request = new ScheduleEntryRequest
        {
            DayOfWeek = SelectedDay.DayOfWeek,
            LessonId = SelectedLesson.Id,
            GroupId = SelectedGroup.Id,
            TeacherId = SelectedTeacher.Id,
            CabinetId = SelectedCabinet.Id,
            DisciplineId = SelectedDiscipline.Id
        };

        try
        {
            var result = _editingEntryId.HasValue
                ? await _api.UpdateScheduleEntryAsync(_editingEntryId.Value, request)
                : await _api.CreateScheduleEntryAsync(request);

            if (result.Success)
            {
                IsEditorOpen = false;
                await LoadWeekAsync();
                SetStatus("Урок сохранён.");
                return;
            }

            if (result.Conflicts.Count > 0)
            {
                SetConflict(string.Join(Environment.NewLine, result.Conflicts));
            }
            else
            {
                SetError(result.Error ?? "Не удалось сохранить урок.");
            }
        }
        catch
        {
            SetError("Не удалось сохранить урок. Проверьте подключение к API.");
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    private void Cancel()
    {
        IsEditorOpen = false;
        SetError(null);
        SetConflict(null);
    }

    [RelayCommand]
    private void PreviousWeek() => SelectedDate = (SelectedDate ?? DateTimeOffset.Now).AddDays(-7);

    [RelayCommand]
    private void NextWeek() => SelectedDate = (SelectedDate ?? DateTimeOffset.Now).AddDays(7);

    [RelayCommand]
    private void CurrentWeek() => SelectedDate = DateTimeOffset.Now.Date;

    [RelayCommand]
    private async Task RefreshAsync() => await LoadWeekAsync();

    partial void OnSelectedCorpusChanged(CorpusDto? value)
    {
        if (_suppressReload || value is null)
            return;

        _ = LoadCorpusAsync(value.Id);
    }

    partial void OnSelectedGroupChanged(GroupDto? value)
    {
        if (_suppressReload || value is null)
            return;

        _ = LoadWeekAsync();
    }

    partial void OnSelectedDateChanged(DateTimeOffset? value)
    {
        if (_suppressReload)
            return;

        _ = LoadWeekAsync();
    }

    private void SetError(string? message)
    {
        ErrorMessage = message;
        OnPropertyChanged(nameof(HasError));
    }

    private void SetConflict(string? message)
    {
        ConflictMessage = message;
        OnPropertyChanged(nameof(HasConflict));
    }

    private void SetStatus(string? message)
    {
        StatusMessage = message;
        OnPropertyChanged(nameof(HasStatus));
    }

    private static int IsoDayOfWeek(DateTime date) => ((int)date.DayOfWeek + 6) % 7 + 1;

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

    private static string FormatShort(string date) =>
        DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed.ToString("dd.MM", CultureInfo.InvariantCulture)
            : date;
}

public sealed class DayOption
{
    public DayOption(int dayOfWeek, string title)
    {
        DayOfWeek = dayOfWeek;
        Title = title;
    }

    public int DayOfWeek { get; }
    public string Title { get; }
}

public sealed class ScheduleEditorRowViewModel
{
    public int LessonNumber { get; init; }
    public string TimeRange { get; init; } = string.Empty;
    public List<ScheduleEditorCellViewModel> Cells { get; init; } = new();
}

public sealed class ScheduleEditorCellViewModel
{
    public ScheduleEditorCellViewModel(Action<ScheduleEditorCellViewModel> select)
    {
        SelectCommand = new RelayCommand(() => select(this));
    }

    public int DayOfWeek { get; init; }
    public ScheduleLessonDto Lesson { get; init; } = new();
    public ScheduleEntryDto? Entry { get; init; }
    public IRelayCommand SelectCommand { get; }

    public bool HasEntry => Entry is not null;
    public string Discipline => Entry?.Discipline ?? string.Empty;
    public string Teacher => Entry?.Teacher ?? string.Empty;
    public string CabinetLabel => Entry?.CabinetLabel ?? string.Empty;
    public string Background => HasEntry ? "#F4FAF8" : "#FFFFFF";
    public string BorderBrush => HasEntry ? "#CFE6DF" : "#E2ECE9";
    public string EmptyText => "+";
}
