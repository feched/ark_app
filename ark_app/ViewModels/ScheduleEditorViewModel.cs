using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using ark_app.Models;
using ark_app.Services;
using ARK_Domain.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ark_app.ViewModels;

/// <summary>
/// Редактор расписания на один день: уроки (1–8) по вертикали,
/// группы корпуса по горизонтали. Клик по ячейке открывает встроенную
/// форму выбора дисциплины, преподавателя и аудитории.
/// </summary>
public partial class ScheduleEditorViewModel : ObservableObject
{
    private readonly IApiClient _api;

    private CorpusScheduleDto? _day;
    private List<DisciplineDto> _allDisciplines = new();
    private bool _suppressReload;
    private int? _editingEntryId;
    private int? _groupsAcademicYear;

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

    [ObservableProperty] private DateTimeOffset? _selectedDate = DateTimeOffset.Now.Date;
    [ObservableProperty] private string _dateHeader = string.Empty;

    [ObservableProperty] private ObservableCollection<ScheduleEditorGroupViewModel> _groupColumns = new();
    [ObservableProperty] private ObservableCollection<ScheduleEditorRowViewModel> _rows = new();

    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _isSaving;
    [ObservableProperty] private bool _isEditorOpen;
    [ObservableProperty] private bool _isEditing;
    [ObservableProperty] private string _editorTitle = "Новый урок";
    [ObservableProperty] private string _editorSubtitle = string.Empty;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private string? _conflictMessage;
    [ObservableProperty] private string? _statusMessage;
    [ObservableProperty] private string? _warningMessage;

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
    public bool HasWarning => !string.IsNullOrWhiteSpace(WarningMessage);
    public bool HasGeneratorError => !string.IsNullOrWhiteSpace(GeneratorError);
    public bool HasGeneratorSummary => !string.IsNullOrWhiteSpace(GeneratorSummary);
    public bool HasGroups => GroupColumns.Count > 0;
    public int GroupColumnCountSafe => Math.Max(1, GroupColumns.Count);
    public bool IsEmpty => Rows.Count == 0 || GroupColumns.Count == 0;

    public ScheduleEditorViewModel(IApiClient api)
    {
        _api = api;
        UpdateDateHeader();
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
            var date = SelectedDate?.Date ?? DateTime.Today;
            _groupsAcademicYear = AcademicYear.StartYear(date);

            var groupsTask = _api.GetGroupsAsync(corpusId, date);
            var lessonsTask = _api.GetLessonsAsync(corpusId);
            var cabinetsTask = _api.GetLookupCabinetsAsync(corpusId);
            await Task.WhenAll(groupsTask, lessonsTask, cabinetsTask);

            Groups = new ObservableCollection<GroupDto>(groupsTask.Result ?? new List<GroupDto>());
            Lessons = new ObservableCollection<ScheduleLessonDto>(
                (lessonsTask.Result ?? new List<ScheduleLessonDto>())
                    .Where(l => l.Number is >= 1 and <= 8)
                    .OrderBy(l => l.Number));
            Cabinets = new ObservableCollection<CabinetDto>(cabinetsTask.Result ?? new List<CabinetDto>());

            _suppressReload = true;
            SelectedGroup = Groups.FirstOrDefault();
            SelectedLesson = Lessons.FirstOrDefault();
            SelectedCabinet = Cabinets.FirstOrDefault();
            _suppressReload = false;

            await LoadDayAsync();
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

    private async Task LoadDayAsync()
    {
        if (SelectedCorpus is null)
        {
            ResetGrid();
            return;
        }

        IsLoading = true;
        SetError(null);
        SetConflict(null);
        SetWarning(null);

        try
        {
            var date = SelectedDate?.Date ?? DateTime.Today;
            _day = await _api.GetCorpusScheduleAsync(SelectedCorpus.Id, date, SelectedSemester);
            BuildGrid();
            SetStatus($"Расписание на {DateHeader} загружено.");
        }
        catch
        {
            _day = null;
            ResetGrid();
            SetError("Не удалось загрузить расписание на выбранный день.");
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void ResetGrid()
    {
        GroupColumns = new ObservableCollection<ScheduleEditorGroupViewModel>();
        Rows = new ObservableCollection<ScheduleEditorRowViewModel>();
        OnPropertyChanged(nameof(IsEmpty));
    }

    private void BuildGrid()
    {
        if (_day is null)
        {
            ResetGrid();
            return;
        }

        var groups = _day.Groups ?? new List<CorpusScheduleGroupDto>();
        var lessons = (_day.Lessons ?? new List<ScheduleLessonDto>())
            .Where(l => l.Number is >= 1 and <= 8)
            .OrderBy(l => l.Number)
            .ToList();

        if (lessons.Count == 0)
            lessons = Lessons.ToList();

        GroupColumns = new ObservableCollection<ScheduleEditorGroupViewModel>(
            groups.Select(g => new ScheduleEditorGroupViewModel
            {
                GroupId = g.GroupId,
                NumberGroup = g.NumberGroup,
                DisplayName = g.DisplayName,
                CourseName = g.CourseName
            }));

        var rows = new List<ScheduleEditorRowViewModel>();
        foreach (var lesson in lessons)
        {
            var cells = groups.Select(group =>
            {
                var entry = group.Entries.FirstOrDefault(e => e.LessonNumber == lesson.Number);
                var cell = new ScheduleEditorCellViewModel(EditCell)
                {
                    DayOfWeek = _day.DayOfWeek,
                    GroupId = group.GroupId,
                    GroupNumber = group.NumberGroup,
                    Lesson = lesson,
                    Entry = entry
                };
                return cell;
            }).ToList();

            rows.Add(new ScheduleEditorRowViewModel
            {
                LessonNumber = lesson.Number,
                TimeRange = lesson.TimeRange,
                Cells = cells
            });
        }

        Rows = new ObservableCollection<ScheduleEditorRowViewModel>(rows);
        OnPropertyChanged(nameof(IsEmpty));
    }

    partial void OnGroupColumnsChanged(ObservableCollection<ScheduleEditorGroupViewModel> value)
    {
        // Заголовок сетки растягивает группы по горизонтали; без уведомления
        // UniformGrid остаётся с одной колонкой и складывает группы в столбик.
        OnPropertyChanged(nameof(GroupColumnCountSafe));
        OnPropertyChanged(nameof(HasGroups));
        OnPropertyChanged(nameof(IsEmpty));
    }

    private void EditCell(ScheduleEditorCellViewModel cell)
    {
        _editingEntryId = cell.Entry?.Id;
        SelectedGroup = Groups.FirstOrDefault(g => g.Id == cell.GroupId)
                        ?? new GroupDto { Id = cell.GroupId, NumberGroup = cell.GroupNumber };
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

        EditorSubtitle = $"{LessonLabel(cell.Lesson.Number)} · Группа {cell.GroupNumber} · {ShortDayName(cell.DayOfWeek)}";
        SetError(null);
        SetConflict(null);
        SetStatus(null);
        SetWarning(null);
        IsEditorOpen = true;

        _ = LoadRemainingAsync();
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (SelectedGroup is null || SelectedLesson is null ||
            SelectedDiscipline is null || SelectedTeacher is null || SelectedCabinet is null)
        {
            SetError("Заполните все поля урока.");
            return;
        }

        IsSaving = true;
        SetError(null);
        SetConflict(null);
        SetStatus(null);
        SetWarning(null);

        var dayOfWeek = IsoDayOfWeek(_day?.DayOfWeek ?? IsoDayOfWeek(SelectedDate?.Date ?? DateTime.Today));
        var request = new ScheduleEntryRequest
        {
            DayOfWeek = dayOfWeek,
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
                await LoadDayAsync();
                SetStatus("Урок сохранён.");
                SetWarning(result.Warnings.Count > 0
                    ? string.Join(Environment.NewLine, result.Warnings)
                    : null);
                return;
            }

            if (result.Conflicts.Count > 0)
                SetConflict(string.Join(Environment.NewLine, result.Conflicts));
            else
                SetError(result.Error ?? "Не удалось сохранить урок.");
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
            var remaining = await _api.GetRemainingHoursAsync(groupId, disciplineId, semester);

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

    // --- Генератор черновика ---

    [RelayCommand]
    private void OpenGenerator()
    {
        GeneratorGroup = SelectedGroup ?? Groups.FirstOrDefault();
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

            await LoadDayAsync();
            SetStatus($"Черновик сохранён: {savedCount} ур.");
            SetWarning(result.Warnings.Count > 0
                ? string.Join(Environment.NewLine, result.Warnings)
                : null);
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

    // --- Навигация по дням ---

    [RelayCommand]
    private void PreviousDay() => SelectedDate = (SelectedDate ?? DateTimeOffset.Now).AddDays(-1);

    [RelayCommand]
    private void NextDay() => SelectedDate = (SelectedDate ?? DateTimeOffset.Now).AddDays(1);

    [RelayCommand]
    private void Today() => SelectedDate = DateTimeOffset.Now.Date;

    [RelayCommand]
    private async Task RefreshAsync() => await LoadDayAsync();

    partial void OnSelectedCorpusChanged(CorpusDto? value)
    {
        if (_suppressReload || value is null)
            return;

        _ = LoadCorpusAsync(value.Id);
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
        UpdateDateHeader();

        if (_suppressReload)
            return;

        var date = value?.Date ?? DateTime.Today;
        var year = AcademicYear.StartYear(date);

        // При смене учебного года список групп корпуса тоже меняется.
        if (_groupsAcademicYear != year && SelectedCorpus is not null)
            _ = LoadCorpusAsync(SelectedCorpus.Id);
        else
            _ = LoadDayAsync();
    }

    partial void OnSelectedSemesterChanged(int value)
    {
        if (_suppressReload)
            return;

        _ = LoadDayAsync();
    }

    private void UpdateDateHeader()
    {
        var date = SelectedDate?.Date ?? DateTime.Today;
        var text = date.ToString("dddd, d MMMM yyyy", new CultureInfo("ru-RU"));
        DateHeader = char.ToUpper(text[0], new CultureInfo("ru-RU")) + text[1..];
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

    private void SetWarning(string? message)
    {
        WarningMessage = message;
        OnPropertyChanged(nameof(HasWarning));
    }

    private void SetGeneratorError(string? message)
    {
        GeneratorError = message;
        OnPropertyChanged(nameof(HasGeneratorError));
    }

    private static int IsoDayOfWeek(DateTime date) => ((int)date.DayOfWeek + 6) % 7 + 1;

    private static int IsoDayOfWeek(int dayOfWeek) => dayOfWeek is >= 1 and <= 7 ? dayOfWeek : 1;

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

    private static string LessonLabel(int number) => $"{number} урок";
}

public sealed class ScheduleEditorGroupViewModel
{
    public int GroupId { get; init; }
    public string NumberGroup { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string CourseName { get; init; } = string.Empty;
}

public sealed class ScheduleEditorRowViewModel
{
    public int LessonNumber { get; init; }
    public string TimeRange { get; init; } = string.Empty;
    public List<ScheduleEditorCellViewModel> Cells { get; init; } = new();
    public int SafeColumnCount => Math.Max(1, Cells.Count);
}

public sealed class ScheduleEditorCellViewModel
{
    public ScheduleEditorCellViewModel(Action<ScheduleEditorCellViewModel> select)
    {
        SelectCommand = new RelayCommand(() => select(this));
    }

    public int DayOfWeek { get; init; }
    public int GroupId { get; init; }
    public string GroupNumber { get; init; } = string.Empty;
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
    public string Tooltip => HasEntry ? "Изменить урок" : "Добавить урок";
}
