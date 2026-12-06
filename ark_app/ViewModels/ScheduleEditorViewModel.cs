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
    private List<DisciplineDto> _allDisciplines = new();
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

    [ObservableProperty] private ObservableCollection<int> _semesterOptions =
        new(Enumerable.Range(1, 12));
    [ObservableProperty] private int _selectedSemester = 1;

    [ObservableProperty] private bool _hasRemainingInfo;
    [ObservableProperty] private bool _isRemainingNormal;
    [ObservableProperty] private bool _isRemainingExceeded;
    [ObservableProperty] private string _remainingText = string.Empty;
    [ObservableProperty] private double _remainingProgress;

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

    // Генератор черновика расписания.
    [ObservableProperty] private bool _isGeneratorOpen;
    [ObservableProperty] private bool _isGenerating;
    [ObservableProperty] private bool _isSavingDraft;
    [ObservableProperty] private GroupDto? _generatorGroup;
    [ObservableProperty] private int _generatorSemester = 1;
    [ObservableProperty] private ObservableCollection<GeneratedLessonDto> _generatedLessons = new();
    [ObservableProperty] private ObservableCollection<GeneratedLessonFailureDto> _failedLessons = new();
    [ObservableProperty] private bool _hasDraftPreview;
    [ObservableProperty] private bool _hasFailedLessons;
    [ObservableProperty] private string _generatorSummary = string.Empty;
    [ObservableProperty] private string? _generatorError;

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool HasConflict => !string.IsNullOrWhiteSpace(ConflictMessage);
    public bool HasStatus => !string.IsNullOrWhiteSpace(StatusMessage);
    public bool HasGeneratorError => !string.IsNullOrWhiteSpace(GeneratorError);
    public bool HasGeneratorSummary => !string.IsNullOrWhiteSpace(GeneratorSummary);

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

            _allDisciplines = await _api.GetDisciplinesAsync() ?? new List<DisciplineDto>();
            Disciplines = new ObservableCollection<DisciplineDto>(_allDisciplines);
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

            await ReloadGroupContextAsync();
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
            _week = await _api.GetGroupScheduleAsync(SelectedGroup.Id, date, SelectedSemester);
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

    private async Task ReloadGroupContextAsync()
    {
        if (SelectedGroup is null)
        {
            ClearRemaining();
            await LoadWeekAsync();
            return;
        }

        await LoadCurriculumAsync();
        await LoadWeekAsync();
        await LoadRemainingAsync();
    }

    /// <summary>
    /// Подтягивает дисциплины учебного плана выбранной группы и семестра.
    /// Если плана нет, остаётся общий справочник дисциплин.
    /// </summary>
    private async Task LoadCurriculumAsync()
    {
        var available = _allDisciplines;

        try
        {
            var plan = await _api.GetScheduleCurriculumAsync(
                SelectedGroup!.Id, SelectedSemester);

            if (plan is { HasPlan: true })
            {
                available = plan.Disciplines
                    .Select(d => new DisciplineDto
                    {
                        Id = d.DisciplineId,
                        NameDiscipline = d.DisciplineName
                    })
                    .ToList();
            }
        }
        catch
        {
            // Без учебного плана редактор продолжает работать со справочником.
            available = _allDisciplines;
        }

        ReplaceDisciplines(available);
    }

    private void ReplaceDisciplines(IEnumerable<DisciplineDto> disciplines)
    {
        var list = disciplines.ToList();
        var currentId = SelectedDiscipline?.Id;

        _suppressReload = true;
        Disciplines = new ObservableCollection<DisciplineDto>(list);
        SelectedDiscipline = list.FirstOrDefault(d => d.Id == currentId)
                             ?? list.FirstOrDefault();
        _suppressReload = false;
    }

    private async Task LoadRemainingAsync()
    {
        if (SelectedGroup is null || SelectedDiscipline is null)
        {
            ClearRemaining();
            return;
        }

        var groupId = SelectedGroup.Id;
        var disciplineId = SelectedDiscipline.Id;
        var semester = SelectedSemester;

        try
        {
            var remaining = await _api.GetRemainingHoursAsync(
                groupId, disciplineId, semester);

            // Пока запрос выполнялся, пользователь мог выбрать другую дисциплину.
            if (SelectedGroup?.Id != groupId ||
                SelectedDiscipline?.Id != disciplineId ||
                SelectedSemester != semester)
            {
                return;
            }

            ApplyRemaining(remaining);
        }
        catch
        {
            ClearRemaining();
        }
    }

    private void ApplyRemaining(RemainingHoursDto? remaining)
    {
        if (remaining is null || !remaining.HasPlan)
        {
            ClearRemaining();
            return;
        }

        HasRemainingInfo = true;
        IsRemainingExceeded = remaining.Remaining <= 0;
        IsRemainingNormal = !IsRemainingExceeded;
        RemainingProgress = remaining.Planned > 0
            ? Math.Min(100, remaining.Scheduled * 100.0 / remaining.Planned)
            : 100;
        RemainingText =
            $"План: {remaining.Planned} ч · запланировано: {remaining.Scheduled} ч · " +
            $"осталось: {remaining.Remaining} ч ({remaining.LessonsRemaining} ур.)";
    }

    private void ClearRemaining()
    {
        HasRemainingInfo = false;
        IsRemainingNormal = false;
        IsRemainingExceeded = false;
        RemainingText = string.Empty;
        RemainingProgress = 0;
    }

    private DisciplineDto? FindDiscipline(int disciplineId)
    {
        var found = Disciplines.FirstOrDefault(d => d.Id == disciplineId);
        if (found is not null)
            return found;

        var fromCatalog = _allDisciplines.FirstOrDefault(d => d.Id == disciplineId);
        if (fromCatalog is not null)
            Disciplines.Add(fromCatalog);

        return fromCatalog;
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
            SelectedDiscipline = FindDiscipline(cell.Entry.DisciplineId);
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
            DisciplineId = SelectedDiscipline.Id,
            SemesterNumber = SelectedSemester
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
    private void OpenGenerator()
    {
        GeneratorGroup = SelectedGroup;
        GeneratorSemester = SelectedSemester;
        GeneratedLessons = new ObservableCollection<GeneratedLessonDto>();
        FailedLessons = new ObservableCollection<GeneratedLessonFailureDto>();
        HasDraftPreview = false;
        HasFailedLessons = false;
        GeneratorSummary = string.Empty;
        SetGeneratorError(null);
        IsGeneratorOpen = true;
    }

    [RelayCommand]
    private async Task GenerateDraftAsync()
    {
        if (GeneratorGroup is null)
        {
            SetGeneratorError("Выберите группу для генерации.");
            return;
        }

        IsGenerating = true;
        SetGeneratorError(null);

        GeneratedLessons = new ObservableCollection<GeneratedLessonDto>();
        FailedLessons = new ObservableCollection<GeneratedLessonFailureDto>();
        HasDraftPreview = false;
        HasFailedLessons = false;
        GeneratorSummary = string.Empty;

        try
        {
            var result = await _api.GenerateScheduleDraftAsync(
                GeneratorGroup.Id, GeneratorSemester);

            if (!result.Success || result.Draft is null)
            {
                HasDraftPreview = false;
                SetGeneratorError(result.Error ?? "Не удалось сгенерировать черновик.");
                return;
            }

            var draft = result.Draft;
            GeneratedLessons = new ObservableCollection<GeneratedLessonDto>(draft.GeneratedLessons);
            FailedLessons = new ObservableCollection<GeneratedLessonFailureDto>(draft.FailedLessons);
            HasDraftPreview = GeneratedLessons.Count > 0;
            HasFailedLessons = FailedLessons.Count > 0;
            GeneratorSummary = !string.IsNullOrWhiteSpace(draft.Message)
                ? draft.Message!
                : $"Группа {draft.GroupNumber}, семестр {draft.SemesterNumber}: " +
                  $"подготовлено {GeneratedLessons.Count} уроков" +
                  (FailedLessons.Count > 0 ? $", не расставлено дисциплин: {FailedLessons.Count}." : ".");
        }
        catch
        {
            HasDraftPreview = false;
            SetGeneratorError("Не удалось сгенерировать черновик. Проверьте подключение к API.");
        }
        finally
        {
            IsGenerating = false;
        }
    }

    [RelayCommand]
    private async Task SaveDraftAsync()
    {
        if (GeneratedLessons.Count == 0)
            return;

        IsSavingDraft = true;
        SetGeneratorError(null);

        var lessons = GeneratedLessons.Select(lesson => new ScheduleEntryRequest
        {
            DayOfWeek = lesson.DayOfWeek,
            LessonId = lesson.LessonId,
            GroupId = lesson.GroupId,
            TeacherId = lesson.TeacherId,
            CabinetId = lesson.CabinetId,
            DisciplineId = lesson.DisciplineId,
            SemesterNumber = lesson.SemesterNumber
        }).ToList();

        try
        {
            var result = await _api.SaveScheduleDraftAsync(lessons);

            if (!result.Success)
            {
                SetGeneratorError(result.Conflicts.Count > 0
                    ? string.Join(Environment.NewLine, result.Conflicts)
                    : result.Error ?? "Не удалось сохранить черновик.");
                return;
            }

            var group = GeneratorGroup;
            var semester = GeneratorSemester;
            var savedCount = lessons.Count;

            IsGeneratorOpen = false;

            _suppressReload = true;
            if (group is not null)
                SelectedGroup = group;
            SelectedSemester = semester;
            _suppressReload = false;

            await ReloadGroupContextAsync();
            SetStatus($"Черновик сохранён: {savedCount} ур.");
        }
        catch
        {
            SetGeneratorError("Не удалось сохранить черновик. Проверьте подключение к API.");
        }
        finally
        {
            IsSavingDraft = false;
        }
    }

    [RelayCommand]
    private void CancelGenerator()
    {
        IsGeneratorOpen = false;
        SetGeneratorError(null);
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

        _ = ReloadGroupContextAsync();
    }

    partial void OnSelectedSemesterChanged(int value)
    {
        if (_suppressReload)
            return;

        _ = ReloadGroupContextAsync();
    }

    partial void OnSelectedDisciplineChanged(DisciplineDto? value)
    {
        if (_suppressReload)
            return;

        if (value is null)
        {
            ClearRemaining();
            return;
        }

        _ = LoadRemainingAsync();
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

    private void SetGeneratorError(string? message)
    {
        GeneratorError = message;
        OnPropertyChanged(nameof(HasGeneratorError));
    }

    partial void OnGeneratorErrorChanged(string? value) =>
        OnPropertyChanged(nameof(HasGeneratorError));

    partial void OnGeneratorSummaryChanged(string value) =>
        OnPropertyChanged(nameof(HasGeneratorSummary));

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
