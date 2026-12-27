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
/// Редактор расписания на один день: уроки (1–8) по вертикали,
/// группы корпуса по горизонтали. Клик по ячейке открывает встроенную
/// форму выбора дисциплины, преподавателя и аудитории.
/// </summary>
public partial class ScheduleEditorViewModel : ObservableObject
{
    /// <summary>С какого процента начинать предупреждать о близком лимите.</summary>
    private const double RemainingWarningThreshold = 85;

    private readonly IApiClient _api;
    private readonly Dictionary<(int GroupId, int Semester), ScheduleCurriculumDto?> _plansByGroup = new();

    private CorpusScheduleDto? _day;
    private List<DisciplineDto> _allDisciplines = new();
    private List<TeacherDto> _allTeachers = new();
    private bool _suppressReload;
    private bool _suppressTeacherReload;
    private int _teacherLoadVersion;
    private int _remainingLoadVersion;
    private int _subgroupLoadVersion;
    private int? _editingEntryId;
    private int? _editingEntrySemester;
    private int? _deletingEntryId;
    private int? _deletingSpecialEntryId;
    private int _deletingSpecialGroupId;
    private string _deletingSpecialKind = "Practice";
    private string? _deletingSpecialPracticeType;
    private DateOnly _deletingSpecialDate;
    private int? _editingSpecialEntryId;
    private int _editingSpecialGroupId;
    private ScheduleEntryDto? _editingSpecialEntry;
    private ScheduleEntryDto? _editingEntry;
    private string _examDialogGroupNumber = string.Empty;
    private string _practiceDialogGroupNumber = string.Empty;

    private ScheduleEntryRequest? _clipboard;
    private string _clipboardDescription = string.Empty;
    private ScheduleEditorCellViewModel? _selectedCell;
    private ScheduleEditorCellViewModel? _pasteTarget;

    [ObservableProperty] private ObservableCollection<CorpusDto> _corpuses = new();
    [ObservableProperty] private CorpusDto? _selectedCorpus;

    [ObservableProperty] private ObservableCollection<GroupDto> _groups = new();
    [ObservableProperty] private GroupDto? _selectedGroup;

    [ObservableProperty] private ObservableCollection<ScheduleLessonDto> _lessons = new();
    [ObservableProperty] private ScheduleLessonDto? _selectedLesson;

    [ObservableProperty] private ObservableCollection<DisciplineDto> _disciplines = new();
    [ObservableProperty] private DisciplineDto? _selectedDiscipline;

    /// <summary>Подсказки поиска дисциплины по индексу и названию.</summary>
    [ObservableProperty] private ObservableCollection<DisciplineDto> _disciplineSuggestions = new();
    [ObservableProperty] private bool _isDisciplineSuggestionsOpen;

    /// <summary>Выбранная подгруппа для урока.</summary>
    [ObservableProperty] private ObservableCollection<SubgroupDto> _subgroups = new();
    [ObservableProperty] private SubgroupDto? _selectedSubgroup;
    [ObservableProperty] private bool _isLessonBySubgroups;

    /// <summary>
    /// Текст в поле дисциплины. Нужен, чтобы введённое вручную название
    /// (без клика по подсказке) всё равно превращалось в выбранную дисциплину.
    /// </summary>
    [ObservableProperty] private string _disciplineText = string.Empty;
    private bool _syncingDisciplineText;

    /// <summary>
    /// Серые подсказки в пустом поле дисциплины — примеры дисциплин из
    /// справочника. Пользователь начинает вводить текст, и под полем
    /// появляется отфильтрованный список подходящих дисциплин.
    /// </summary>
    public string DisciplinePlaceholder
    {
        get
        {
            var names = _allDisciplines
                .Where(d => !string.IsNullOrWhiteSpace(d.NameDiscipline))
                .Select(d => d.NameDiscipline)
                .Take(4)
                .ToList();
            return names.Count == 0
                ? "Начните вводить название или индекс дисциплины"
                : "Например: " + string.Join(", ", names);
        }
    }

    [ObservableProperty] private bool _hasRemainingInfo;
    [ObservableProperty] private bool _isRemainingLoading;
    [ObservableProperty] private bool _isRemainingNormal;
    [ObservableProperty] private bool _isRemainingWarning;
    [ObservableProperty] private bool _isRemainingExceeded;
    [ObservableProperty] private bool _isRemainingNoPlan;
    [ObservableProperty] private string _remainingText = string.Empty;
    [ObservableProperty] private string _remainingPercentText = string.Empty;
    [ObservableProperty] private double _remainingProgress;

    [ObservableProperty] private ObservableCollection<TeacherDto> _teachers = new();
    [ObservableProperty] private TeacherDto? _selectedTeacher;
    [ObservableProperty] private string? _teacherAvailabilityMessage;

    public bool HasTeacherAvailabilityMessage =>
        !string.IsNullOrWhiteSpace(TeacherAvailabilityMessage);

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
    [ObservableProperty] private decimal _lessonCount = 1;
    [ObservableProperty] private string _editorTitle = "Новый урок";
    [ObservableProperty] private string _editorSubtitle = string.Empty;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private string? _conflictMessage;
    [ObservableProperty] private string? _statusMessage;

    // Копирование урока в другую ячейку через контекстное меню или Ctrl+C / Ctrl+V.
    [ObservableProperty] private bool _hasClipboard;
    [ObservableProperty] private string _clipboardSummary = string.Empty;
    [ObservableProperty] private bool _isPasteConfirmOpen;
    [ObservableProperty] private string _pasteSummary = string.Empty;

    // Удаление урока с подтверждением.
    [ObservableProperty] private bool _isDeleteConfirmOpen;
    [ObservableProperty] private string _deleteSummary = string.Empty;
    [ObservableProperty] private string _deleteConfirmTitle = "Удалить урок?";

    // M16: выбор аудитории для экзамена из контекстного меню группы.
    [ObservableProperty] private bool _isExamDialogOpen;
    [ObservableProperty] private int _examDialogGroupId;
    [ObservableProperty] private string _examDialogSummary = string.Empty;
    [ObservableProperty] private string _examDialogTitle = "Провести экзамен";
    [ObservableProperty] private string _examDialogSubmitLabel = "Разместить";
    [ObservableProperty] private CabinetDto? _selectedExamCabinet;

    // M18: дисциплина, преподаватель и ассистенты экзамена.
    [ObservableProperty] private ObservableCollection<DisciplineDto> _examDisciplines = new();
    [ObservableProperty] private DisciplineDto? _selectedExamDiscipline;
    [ObservableProperty] private ObservableCollection<TeacherDto> _examTeachers = new();
    [ObservableProperty] private TeacherDto? _selectedExamTeacher;
    [ObservableProperty] private bool _hasExamAssistants;
    [ObservableProperty] private ObservableCollection<ExamAssistantOptionViewModel> _examAssistantOptions = new();

    // Редактирование практики (вид из учебного плана).
    [ObservableProperty] private bool _isPracticeDialogOpen;
    [ObservableProperty] private int _practiceDialogGroupId;
    [ObservableProperty] private string _practiceDialogSummary = string.Empty;
    [ObservableProperty] private string _practiceDialogTitle = "Редактировать практику";
    [ObservableProperty] private string _practiceDialogSubmitLabel = "Сохранить";
    [ObservableProperty] private ObservableCollection<PracticeTypeOptionViewModel> _practiceTypeOptions = new();
    [ObservableProperty] private PracticeTypeOptionViewModel? _selectedPracticeType;

    /// <summary>Открыта форма редактирования существующего особого события.</summary>
    [ObservableProperty] private bool _isEditingSpecial;

    // M18: замена преподавателя на уроке.
    [ObservableProperty] private bool _isReplacementDialogOpen;
    [ObservableProperty] private ObservableCollection<TeacherDto> _replacementCandidates = new();
    [ObservableProperty] private TeacherDto? _selectedReplacementTeacher;

    // Генератор черновика расписания.
    [ObservableProperty] private bool _isGeneratorOpen;
    [ObservableProperty] private bool _isGenerating;
    [ObservableProperty] private bool _isSavingDraft;
    [ObservableProperty] private GroupDto? _generatorGroup;
    [ObservableProperty] private ObservableCollection<GeneratedLessonDto> _generatedLessons = new();
    [ObservableProperty] private ObservableCollection<GeneratedLessonFailureDto> _failedLessons = new();
    [ObservableProperty] private bool _hasDraftPreview;
    [ObservableProperty] private bool _hasFailedLessons;
    [ObservableProperty] private string _generatorSummary = string.Empty;
    [ObservableProperty] private string? _generatorError;

    // Ошибки форм: каждая показывается внутри своей открытой модалки/попапа.
    [ObservableProperty] private string? _examError;
    [ObservableProperty] private string? _practiceError;
    [ObservableProperty] private string? _replacementError;
    [ObservableProperty] private string? _deleteError;

    public int GeneratorSemester => ResolveSemester(GeneratorGroup, SelectedDateOrToday);

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool HasConflict => !string.IsNullOrWhiteSpace(ConflictMessage);
    public bool HasStatus => !string.IsNullOrWhiteSpace(StatusMessage);
    public bool HasGeneratorError => !string.IsNullOrWhiteSpace(GeneratorError);
    public bool HasGeneratorSummary => !string.IsNullOrWhiteSpace(GeneratorSummary);
    public bool HasExamError => !string.IsNullOrWhiteSpace(ExamError);
    public bool HasPracticeError => !string.IsNullOrWhiteSpace(PracticeError);
    public bool HasReplacementError => !string.IsNullOrWhiteSpace(ReplacementError);
    public bool HasDeleteError => !string.IsNullOrWhiteSpace(DeleteError);

    /// <summary>
    /// Ошибка показывается в панели урока, только когда не открыт ни один
    /// попап или модальное окно: у них для ошибки своё место.
    /// </summary>
    public bool ShowPanelError => HasError && !IsReplacementDialogOpen &&
                                  !IsExamDialogOpen && !IsPracticeDialogOpen &&
                                  !IsDeleteConfirmOpen && !IsPasteConfirmOpen &&
                                  !IsGeneratorOpen;
    public bool HasGroups => GroupColumns.Count > 0;
    public int GroupColumnCountSafe => Math.Max(1, GroupColumns.Count);
    public bool IsEmpty => Rows.Count == 0 || GroupColumns.Count == 0;

    /// <summary>В панели открыт обычный (не особый) урок — доступны замены.</summary>
    public bool IsEditingLesson => IsEditorOpen && IsEditing && _editingEntry is not null &&
                                   !_editingEntry.IsSpecial && _editingEntry.Id > 0;
    public bool CanAssignReplacement => IsEditingLesson;
    public bool HasReplacement => IsEditingLesson && _editingEntry!.IsReplacement;
    public bool ShowExamAssistantOptions => HasExamAssistants && ExamAssistantOptions.Count > 0;

    /// <summary>
    /// В занятой ячейке уже есть урок одной подгруппы — можно добавить
    /// параллельный урок для второй подгруппы в том же слоте.
    /// </summary>
    public bool CanAddSecondSubgroup =>
        IsEditorOpen && IsEditing && IsLessonBySubgroups &&
        _selectedCell?.Entries.Count == 1 &&
        _selectedCell.Entries[0].SubgroupId.HasValue;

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
            OnPropertyChanged(nameof(DisciplinePlaceholder));

            var teachers = await _api.GetTeachersAsync() ?? new List<TeacherDto>();
            _allTeachers = teachers.ToList();
            Teachers = new ObservableCollection<TeacherDto>(_allTeachers);

            _suppressTeacherReload = true;
            SelectedDiscipline = Disciplines.FirstOrDefault();
            SelectedTeacher = Teachers.FirstOrDefault();
            _suppressTeacherReload = false;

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

        try
        {
            var date = SelectedDate?.Date ?? DateTime.Today;
            _day = await _api.GetCorpusScheduleAsync(SelectedCorpus.Id, date);
            await LoadPlansForDayAsync(_day);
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
        OnPropertyChanged(nameof(HasGroups));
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
            groups.Select(g =>
            {
                var semester = ResolveSemesterForGroupId(g.GroupId, g.CourseName);
                var plan = GetCachedPlan(g.GroupId, semester);
                var practiceTypes = plan?.Practices
                    .Select(p => p.PracticeType)
                    .Where(t => !string.IsNullOrWhiteSpace(t))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList() ?? new List<string>();
                var entries = g.Entries ?? new List<ScheduleEntryDto>();

                return new ScheduleEditorGroupViewModel
                {
                    GroupId = g.GroupId,
                    NumberGroup = g.NumberGroup,
                    CourseName = g.CourseName,
                    HasPlan = plan?.HasPlan == true,
                    HasUpPractice = practiceTypes.Contains("UP", StringComparer.OrdinalIgnoreCase),
                    HasPpPractice = practiceTypes.Contains("PP", StringComparer.OrdinalIgnoreCase),
                    HasPpdPractice = practiceTypes.Contains("PPD", StringComparer.OrdinalIgnoreCase),
                    HasExams = plan?.Exams.Count > 0,
                    CanRemovePractice = entries.Any(e => IsSpecialOfKind(e, "Practice")),
                    CanRemoveExam = entries.Any(e => IsSpecialOfKind(e, "Exam")),
                    PlacePracticeCommand = new RelayCommand<string>(type =>
                    {
                        if (!string.IsNullOrWhiteSpace(type))
                            _ = PlacePracticeAsync(g.GroupId, type!);
                    }),
                    PlaceExamCommand = new RelayCommand(() => OpenExamDialog(g.GroupId)),
                    RemovePracticeCommand = new RelayCommand(() => _ = RemoveSpecialAsync(g.GroupId, "Practice")),
                    RemoveExamCommand = new RelayCommand(() => _ = RemoveSpecialAsync(g.GroupId, "Exam"))
                };
            }));

        var rows = new List<ScheduleEditorRowViewModel>();
        foreach (var lesson in lessons)
        {
            var cells = groups.Select(group =>
            {
                var entries = group.Entries
                    .Where(e => e.LessonNumber == lesson.Number)
                    .OrderBy(e => e.SubgroupNumber)
                    .ThenBy(e => e.Id)
                    .ToList();
                var cell = new ScheduleEditorCellViewModel(
                    EditCell, EditEntry, CopyCell, PasteCell, ContinueCell, RequestDeleteCell)
                {
                    DayOfWeek = _day.DayOfWeek,
                    Date = _day.Date,
                    GroupId = group.GroupId,
                    GroupNumber = group.NumberGroup,
                    Lesson = lesson,
                    Entry = entries.FirstOrDefault(),
                    Entries = entries
                };
                cell.InitializeEntryLines();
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

    partial void OnIsEditingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanAddSecondSubgroup));
        NotifyEditingEntryChanged();
    }

    partial void OnTeacherAvailabilityMessageChanged(string? value) =>
        OnPropertyChanged(nameof(HasTeacherAvailabilityMessage));

    partial void OnSelectedSubgroupChanged(SubgroupDto? value)
    {
        if (_suppressTeacherReload)
            return;

        // Подгруппа определяет и вид занятия (практика), и закреплённого
        // за ней преподавателя.
        _ = LoadTeachersAsync(SelectedDiscipline?.Id);
    }

    partial void OnIsLessonBySubgroupsChanged(bool value)
    {
        OnPropertyChanged(nameof(CanAddSecondSubgroup));
        if (_suppressTeacherReload)
            return;

        _ = LoadTeachersAsync(SelectedDiscipline?.Id);
    }

    partial void OnIsEditorOpenChanged(bool value)
    {
        OnPropertyChanged(nameof(CanAddSecondSubgroup));
        NotifyEditingEntryChanged();
    }

    partial void OnHasExamAssistantsChanged(bool value) =>
        OnPropertyChanged(nameof(ShowExamAssistantOptions));

    partial void OnSelectedPracticeTypeChanged(PracticeTypeOptionViewModel? value) =>
        RefreshPracticeDialogSummary();

    partial void OnIsExamDialogOpenChanged(bool value) =>
        OnPropertyChanged(nameof(ShowPanelError));

    partial void OnIsPracticeDialogOpenChanged(bool value) =>
        OnPropertyChanged(nameof(ShowPanelError));

    partial void OnIsReplacementDialogOpenChanged(bool value) =>
        OnPropertyChanged(nameof(ShowPanelError));

    partial void OnIsDeleteConfirmOpenChanged(bool value) =>
        OnPropertyChanged(nameof(ShowPanelError));

    partial void OnIsPasteConfirmOpenChanged(bool value) =>
        OnPropertyChanged(nameof(ShowPanelError));

    partial void OnIsGeneratorOpenChanged(bool value) =>
        OnPropertyChanged(nameof(ShowPanelError));

    private void NotifyEditingEntryChanged()
    {
        OnPropertyChanged(nameof(IsEditingLesson));
        OnPropertyChanged(nameof(CanAssignReplacement));
        OnPropertyChanged(nameof(HasReplacement));
    }

    partial void OnGeneratorGroupChanged(GroupDto? value) =>
        OnPropertyChanged(nameof(GeneratorSemester));

    internal void EditCell(ScheduleEditorCellViewModel cell)
    {
        if (cell.Entry is not null)
        {
            EditEntry(cell, cell.Entry);
            return;
        }

        OpenEditor(cell, null);
    }

    internal void EditEntry(ScheduleEditorCellViewModel cell, ScheduleEntryDto entry)
    {
        if (entry.IsSpecial)
        {
            OpenEditSpecial(entry, cell.GroupId, cell.GroupNumber);
            return;
        }

        OpenEditor(cell, entry);
    }

    private void OpenEditSpecial(ScheduleEntryDto entry, int groupId, string? groupNumber = null)
    {
        var actualGroupId = entry.GroupId > 0 ? entry.GroupId : groupId;
        if (string.Equals(entry.SpecialKind, "Exam", StringComparison.OrdinalIgnoreCase))
        {
            OpenExamDialog(actualGroupId, entry, groupNumber);
            return;
        }

        OpenPracticeDialog(actualGroupId, entry, groupNumber);
    }

    // --- M16/M18: практика (УП/ПП/ППД) и экзамен по ПКМ на группе ---

    private async Task PlacePracticeAsync(int groupId, string practiceType)
    {
        practiceType = NormalizePracticeType(practiceType);
        var semester = ResolveSemesterForGroupId(groupId);
        var plan = GetCachedPlan(groupId, semester);
        if (plan is { HasPlan: true } &&
            !plan.Practices.Any(p => string.Equals(p.PracticeType, practiceType,
                StringComparison.OrdinalIgnoreCase)))
        {
            SetError($"В учебном плане группы нет практики {PracticeTypeLabel(practiceType)} " +
                     $"в семестре {semester}.");
            return;
        }

        var error = await PlaceSpecialAsync(groupId, "Practice", practiceType, null);
        if (error is not null)
            SetError(error);
    }

    private void OpenExamDialog(int groupId, ScheduleEntryDto? editingEntry = null,
        string? groupNumber = null)
    {
        SetError(null);
        SetConflict(null);
        SetStatus(null);

        if (Cabinets.Count == 0)
        {
            SetError("В корпусе нет аудиторий для проведения экзамена.");
            return;
        }

        var semester = ResolveSemesterForGroupId(groupId);
        var plan = GetCachedPlan(groupId, semester);
        var exams = plan?.Exams ?? new List<ScheduleCurriculumExamDto>();
        if (editingEntry is null && exams.Count == 0)
        {
            SetError($"В учебном плане группы нет экзаменов в семестре {semester}.");
            return;
        }

        _editingSpecialEntryId = editingEntry?.Id;
        _editingSpecialEntry = editingEntry;
        _editingSpecialGroupId = groupId;
        IsEditingSpecial = editingEntry is not null;
        ExamDialogGroupId = groupId;
        var group = Groups.FirstOrDefault(g => g.Id == groupId);
        _examDialogGroupNumber = group?.NumberGroup
                                 ?? groupNumber
                                 ?? GroupColumns.FirstOrDefault(c => c.GroupId == groupId)?.NumberGroup
                                 ?? groupId.ToString();
        var preferredCabinetId = editingEntry is { CabinetId: > 0 }
            ? editingEntry.CabinetId
            : SelectedExamCabinet?.Id ?? SelectedCabinet?.Id;
        SelectedExamCabinet = Cabinets.FirstOrDefault(c => c.Id == preferredCabinetId)
                              ?? Cabinets.FirstOrDefault();

        var disciplines = exams
            .Select(e => new DisciplineDto
            {
                Id = e.DisciplineId,
                NameDiscipline = e.DisciplineName,
                Code = e.Code
            })
            .ToList();
        if (editingEntry is { DisciplineId: > 0 } &&
            disciplines.All(d => d.Id != editingEntry.DisciplineId))
        {
            disciplines.Insert(0, new DisciplineDto
            {
                Id = editingEntry.DisciplineId,
                NameDiscipline = editingEntry.Discipline
            });
        }

        ExamDisciplines = new ObservableCollection<DisciplineDto>(disciplines);
        var examTeachers = _allTeachers.Count > 0 ? _allTeachers : Teachers.ToList();
        ExamTeachers = new ObservableCollection<TeacherDto>(examTeachers);
        var preferredDisciplineId = editingEntry?.DisciplineId ?? SelectedDiscipline?.Id;
        SelectedExamDiscipline = preferredDisciplineId.HasValue
            ? ExamDisciplines.FirstOrDefault(d => d.Id == preferredDisciplineId.Value)
            : ExamDisciplines.FirstOrDefault();
        var preferredTeacherId = editingEntry?.TeacherId ??
                                 (editingEntry is null ? SelectedTeacher?.Id : null);
        SelectedExamTeacher = preferredTeacherId.HasValue
            ? ExamTeachers.FirstOrDefault(t => t.Id == preferredTeacherId.Value)
            : ExamTeachers.FirstOrDefault();
        HasExamAssistants = editingEntry?.AssistantIds.Count > 0;
        RebuildExamAssistantOptions(editingEntry?.AssistantIds);
        ExamDialogTitle = editingEntry is null ? "Провести экзамен" : "Редактировать экзамен";
        ExamDialogSubmitLabel = editingEntry is null ? "Разместить" : "Сохранить";
        RefreshExamDialogSummary();
        SetExamError(null);
        SetError(null);
        SetConflict(null);
        IsExamDialogOpen = true;
    }

    private void RebuildExamAssistantOptions(IReadOnlyCollection<int>? selectedIds = null)
    {
        var selected = selectedIds?.ToHashSet() ?? ExamAssistantOptions
            .Where(o => o.IsSelected && o.Teacher.Id != SelectedExamTeacher?.Id)
            .Select(o => o.Teacher.Id)
            .ToHashSet();
        ExamAssistantOptions = new ObservableCollection<ExamAssistantOptionViewModel>(
            ExamTeachers
                .Where(t => t.Id != SelectedExamTeacher?.Id)
                .Select(t => new ExamAssistantOptionViewModel(t)
                {
                    IsSelected = selected.Contains(t.Id)
                }));
        OnPropertyChanged(nameof(ShowExamAssistantOptions));
    }

    private void RefreshExamDialogSummary()
    {
        var groupNumber = string.IsNullOrWhiteSpace(_examDialogGroupNumber)
            ? ExamDialogGroupId.ToString()
            : _examDialogGroupNumber;
        var summary = $"Группа {groupNumber} · {DateHeader} · 7 уроков (ЭКЗАМЕН)";
        if (SelectedExamDiscipline is not null)
            summary += $" · {SelectedExamDiscipline.NameDiscipline}";
        if (SelectedExamTeacher is not null)
            summary += $" · {SelectedExamTeacher.FullName}";
        ExamDialogSummary = summary;
    }

    private void OpenPracticeDialog(int groupId, ScheduleEntryDto entry, string? groupNumber = null)
    {
        SetError(null);
        SetConflict(null);
        SetStatus(null);

        var semester = ResolveSemesterForGroupId(groupId);
        var plan = GetCachedPlan(groupId, semester);
        var options = (plan?.Practices ?? new List<ScheduleCurriculumPracticeDto>())
            .GroupBy(p => p.PracticeType, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var first = g.First();
                return new PracticeTypeOptionViewModel
                {
                    PracticeType = first.PracticeType,
                    DisplayLabel = $"{first.PracticeTypeName} — {g.Sum(p => p.Hours)} ч."
                };
            })
            .ToList();
        if (!string.IsNullOrWhiteSpace(entry.PracticeType) &&
            options.All(o => !string.Equals(o.PracticeType, entry.PracticeType,
                StringComparison.OrdinalIgnoreCase)))
        {
            options.Insert(0, new PracticeTypeOptionViewModel
            {
                PracticeType = entry.PracticeType,
                DisplayLabel = string.IsNullOrWhiteSpace(entry.PracticeTypeName)
                    ? entry.PracticeType
                    : entry.PracticeTypeName
            });
        }

        _editingSpecialEntryId = entry.Id;
        _editingSpecialEntry = entry;
        _editingSpecialGroupId = groupId;
        IsEditingSpecial = true;
        PracticeDialogGroupId = groupId;
        var group = Groups.FirstOrDefault(g => g.Id == groupId);
        _practiceDialogGroupNumber = group?.NumberGroup
                                     ?? groupNumber
                                     ?? GroupColumns.FirstOrDefault(c => c.GroupId == groupId)?.NumberGroup
                                     ?? groupId.ToString();
        PracticeTypeOptions = new ObservableCollection<PracticeTypeOptionViewModel>(options);
        SelectedPracticeType = PracticeTypeOptions.FirstOrDefault(o =>
                                   string.Equals(o.PracticeType, entry.PracticeType,
                                       StringComparison.OrdinalIgnoreCase))
                               ?? PracticeTypeOptions.FirstOrDefault();
        PracticeDialogTitle = "Редактировать практику";
        PracticeDialogSubmitLabel = "Сохранить";
        RefreshPracticeDialogSummary();
        SetPracticeError(null);
        SetError(null);
        SetConflict(null);
        IsPracticeDialogOpen = true;
    }

    private void RefreshPracticeDialogSummary()
    {
        var groupNumber = string.IsNullOrWhiteSpace(_practiceDialogGroupNumber)
            ? PracticeDialogGroupId.ToString()
            : _practiceDialogGroupNumber;
        var summary = $"Группа {groupNumber} · {DateHeader} · 8 уроков (ПРАКТИКА)";
        if (SelectedPracticeType is not null)
            summary += $" · {SelectedPracticeType.DisplayLabel}";
        PracticeDialogSummary = summary;
    }

    partial void OnSelectedExamDisciplineChanged(DisciplineDto? value) =>
        RefreshExamDialogSummary();

    partial void OnSelectedExamTeacherChanged(TeacherDto? value)
    {
        RebuildExamAssistantOptions();
        RefreshExamDialogSummary();
    }

    [RelayCommand]
    private void CancelExamDialog()
    {
        IsExamDialogOpen = false;
        _editingSpecialEntryId = null;
        _editingSpecialEntry = null;
        IsEditingSpecial = false;
        SetExamError(null);
    }

    [RelayCommand]
    private async Task ConfirmExamAsync()
    {
        if (!IsExamDialogOpen)
            return;

        SetExamError(null);

        if (SelectedExamCabinet is null)
        {
            SetExamError("Выберите аудиторию для экзамена.");
            return;
        }

        if (SelectedExamDiscipline is null)
        {
            SetExamError("Для экзамена выберите дисциплину.");
            return;
        }

        if (SelectedExamTeacher is null)
        {
            SetExamError("Для экзамена выберите преподавателя.");
            return;
        }

        List<int> assistantIds;
        if (HasExamAssistants)
        {
            assistantIds = ExamAssistantOptions
                .Where(o => o.IsSelected && o.Teacher.Id != SelectedExamTeacher.Id)
                .Select(o => o.Teacher.Id)
                .ToList();
            if (assistantIds.Count == 0)
            {
                SetExamError("Отметьте хотя бы одного ассистента экзамена или снимите галочку.");
                return;
            }
        }
        else
        {
            assistantIds = new List<int>();
        }

        var groupId = _editingSpecialEntry?.GroupId > 0
            ? _editingSpecialEntry.GroupId
            : ExamDialogGroupId;
        var cabinetId = SelectedExamCabinet.Id;
        var disciplineId = SelectedExamDiscipline.Id;
        var teacherId = SelectedExamTeacher.Id;
        var entryId = _editingSpecialEntryId;
        var error = await PlaceSpecialAsync(groupId, "Exam", null, cabinetId,
            disciplineId, teacherId, assistantIds, entryId);
        if (error is not null)
        {
            // Модалка остаётся открытой, чтобы пользователь увидел причину
            // отказа и мог исправить данные, не начиная заново.
            SetExamError(error);
            return;
        }

        IsExamDialogOpen = false;
        _editingSpecialEntryId = null;
        _editingSpecialEntry = null;
        IsEditingSpecial = false;
    }

    [RelayCommand]
    private void CancelPracticeDialog()
    {
        IsPracticeDialogOpen = false;
        _editingSpecialEntryId = null;
        _editingSpecialEntry = null;
        IsEditingSpecial = false;
        SetPracticeError(null);
    }

    [RelayCommand]
    private async Task ConfirmPracticeAsync()
    {
        if (!IsPracticeDialogOpen)
            return;

        SetPracticeError(null);

        if (SelectedPracticeType is null)
        {
            SetPracticeError("Выберите вид практики из учебного плана.");
            return;
        }

        var groupId = _editingSpecialEntry?.GroupId > 0
            ? _editingSpecialEntry.GroupId
            : PracticeDialogGroupId;
        var error = await PlaceSpecialAsync(groupId, "Practice",
            SelectedPracticeType.PracticeType, null,
            entryId: _editingSpecialEntryId);
        if (error is not null)
        {
            SetPracticeError(error);
            return;
        }

        IsPracticeDialogOpen = false;
        _editingSpecialEntryId = null;
        _editingSpecialEntry = null;
        IsEditingSpecial = false;
    }

    /// <summary>Удалить событие, открытое в форме редактирования.</summary>
    [RelayCommand]
    private void RequestDeleteEditingSpecial()
    {
        if (_editingSpecialEntry is null)
            return;

        RequestDeleteSpecial(_editingSpecialEntry, _editingSpecialGroupId);
    }

    private async Task<string?> PlaceSpecialAsync(
        int groupId,
        string kind,
        string? practiceType,
        int? cabinetId,
        int? disciplineId = null,
        int? teacherId = null,
        List<int>? assistantIds = null,
        int? entryId = null)
    {
        if (IsSaving)
            return "Дождитесь завершения текущего сохранения.";

        var date = SelectedDate?.Date ?? DateTime.Today;
        var request = new ScheduleSpecialRequest
        {
            EntryId = entryId,
            Date = DateOnly.FromDateTime(date),
            GroupId = groupId,
            Kind = kind,
            PracticeType = practiceType,
            CabinetId = cabinetId,
            DisciplineId = disciplineId,
            TeacherId = teacherId,
            AssistantIds = assistantIds,
            SemesterNumber = ResolveSemesterForGroupId(groupId)
        };

        IsSaving = true;
        SetError(null);
        SetConflict(null);
        SetStatus(null);

        try
        {
            var result = await _api.PlaceScheduleSpecialAsync(request);
            if (!result.Success)
                return result.Error ?? "Не удалось разместить событие.";

            await LoadDayAsync();
            var fallbackLabel = kind == "Exam"
                ? "Экзамен"
                : $"Практика {PracticeTypeLabel(practiceType)}".TrimEnd();
            SetStatus(string.IsNullOrWhiteSpace(result.Message)
                ? $"{fallbackLabel}: размещено уроков — {result.PlacedCount}."
                : $"{result.Message}.");
            return null;
        }
        catch
        {
            return "Не удалось разместить событие. Проверьте подключение к API.";
        }
        finally
        {
            IsSaving = false;
        }
    }

    private async Task RemoveSpecialAsync(int groupId, string kind)
    {
        if (IsSaving)
            return;

        var date = SelectedDate?.Date ?? DateTime.Today;
        IsSaving = true;
        SetError(null);
        SetConflict(null);
        SetStatus(null);

        try
        {
            var result = await _api.RemoveScheduleSpecialAsync(
                DateOnly.FromDateTime(date), groupId, kind);
            if (!result.Success)
            {
                SetError(result.Error ?? "Не удалось убрать событие.");
                return;
            }

            await LoadDayAsync();
            SetStatus(kind == "Exam"
                ? "Экзамен убран из расписания группы."
                : "Практика убрана из расписания группы.");
        }
        catch
        {
            SetError("Не удалось убрать событие. Проверьте подключение к API.");
        }
        finally
        {
            IsSaving = false;
        }
    }

    private static string NormalizePracticeType(string? practiceType)
    {
        var trimmed = practiceType?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return string.Empty;

        return trimmed.ToUpperInvariant() switch
        {
            "UP" or "УП" => "UP",
            "PP" or "ПП" => "PP",
            "PPD" or "ПДП" or "ППД" or "PDP" => "PPD",
            _ => trimmed
        };
    }

    private static string PracticeTypeLabel(string? practiceType) =>
        NormalizePracticeType(practiceType) switch
        {
            "UP" => "УП",
            "PP" => "ПП",
            "PPD" => "ППД",
            _ => string.Empty
        };

    [RelayCommand]
    private void AddSecondSubgroup()
    {
        if (!CanAddSecondSubgroup || _selectedCell is null)
            return;

        OpenEditor(_selectedCell, null, addSecondSubgroup: true);
    }

    private void OpenEditor(ScheduleEditorCellViewModel cell, ScheduleEntryDto? entry,
        bool addSecondSubgroup = false)
    {
        _editingEntryId = entry?.Id;
        _editingEntrySemester = entry?.SemesterNumber;
        _editingEntry = entry;
        IsReplacementDialogOpen = false;
        SetReplacementError(null);
        _selectedCell = cell;
        SelectedGroup = Groups.FirstOrDefault(g => g.Id == cell.GroupId)
                        ?? new GroupDto { Id = cell.GroupId, NumberGroup = cell.GroupNumber };
        SelectedLesson = Lessons.FirstOrDefault(l => l.Id == cell.Lesson.Id) ?? cell.Lesson;
        LessonCount = 1;

        _suppressTeacherReload = true;
        if (entry is not null)
        {
            SelectedDiscipline = FindDiscipline(entry.DisciplineId);
            SelectedTeacher = Teachers.FirstOrDefault(t => t.Id == entry.TeacherId);
            if (SelectedTeacher is null)
            {
                SelectedTeacher = new TeacherDto
                {
                    Id = entry.TeacherId,
                    FullName = entry.Teacher
                };
                Teachers.Add(SelectedTeacher);
            }
            SelectedCabinet = Cabinets.FirstOrDefault(c => c.Id == entry.CabinetId);
            IsEditing = true;
            EditorTitle = "Редактирование урока";
            IsLessonBySubgroups = entry.SubgroupId.HasValue;
            _ = LoadSubgroupsForEditAsync(cell.GroupId, entry.SubgroupId);
        }
        else
        {
            IsEditing = false;
            EditorTitle = addSecondSubgroup ? "Новый урок (вторая подгруппа)" : "Новый урок";
            // Не подставляем первую дисциплину каталога: у неё может быть
            // 0 часов в этом семестре, и редактор сразу показывал бы
            // «лимит исчерпан». Возьмём дисциплину из плана группы.
            if (addSecondSubgroup)
            {
                var existing = cell.Entries.FirstOrDefault();
                SelectedDiscipline = existing is null ? null : FindDiscipline(existing.DisciplineId);
                SelectedTeacher ??= Teachers.FirstOrDefault();
                SelectedCabinet ??= Cabinets.FirstOrDefault();
                IsLessonBySubgroups = true;
                var usedSubgroupIds = cell.Entries
                    .Where(e => e.SubgroupId.HasValue)
                    .Select(e => e.SubgroupId!.Value)
                    .ToHashSet();
                _ = LoadSubgroupsAsync(cell.GroupId, usedSubgroupIds);
            }
            else
            {
                // Дисциплину заранее не подставляем (никаких «заглушек»):
                // поле пустое, серым показаны примеры дисциплин, пользователь
                // сам начинает вводить текст и выбирает из подсказок.
                SelectedDiscipline = null;
                DisciplineText = string.Empty;
                SelectedTeacher ??= Teachers.FirstOrDefault();
                SelectedCabinet ??= Cabinets.FirstOrDefault();
                IsLessonBySubgroups = false;
                _ = LoadSubgroupsAsync(cell.GroupId);
            }
        }
        _suppressTeacherReload = false;

        if (addSecondSubgroup && SelectedDiscipline is not null)
            _ = LoadTeachersAsync(SelectedDiscipline.Id);

        EditorSubtitle = $"{DateHeader} · {LessonLabel(cell.Lesson.Number)} · Группа {cell.GroupNumber}" +
                         (entry?.SubgroupNumber is { Length: > 0 } subgroup
                             ? $" · Подгруппа {subgroup}"
                             : string.Empty);
        SetError(null);
        SetConflict(null);
        SetStatus(null);
        TeacherAvailabilityMessage = null;
        IsEditorOpen = true;
        NotifyEditingEntryChanged();

        _ = LoadRemainingAsync();
    }

    private async Task LoadSubgroupsAsync(int groupId, IReadOnlySet<int>? excludedSubgroupIds = null)
    {
        var version = ++_subgroupLoadVersion;
        try
        {
            var subgroups = await _api.GetSubgroupsAsync(groupId) ?? new List<SubgroupDto>();
            if (version != _subgroupLoadVersion || SelectedGroup?.Id != groupId)
                return;

            Subgroups = new ObservableCollection<SubgroupDto>(subgroups);
            if (excludedSubgroupIds is not null)
            {
                SelectedSubgroup = subgroups.FirstOrDefault(s => !excludedSubgroupIds.Contains(s.Id))
                                   ?? subgroups.FirstOrDefault();
            }
            else if (SelectedSubgroup is null || subgroups.All(s => s.Id != SelectedSubgroup.Id))
            {
                SelectedSubgroup = Subgroups.FirstOrDefault();
            }
        }
        catch
        {
            if (version == _subgroupLoadVersion)
                Subgroups = new ObservableCollection<SubgroupDto>();
        }
    }

    private async Task LoadSubgroupsForEditAsync(int groupId, int? subgroupId)
    {
        var version = ++_subgroupLoadVersion;
        try
        {
            var subgroups = await _api.GetSubgroupsAsync(groupId) ?? new List<SubgroupDto>();
            if (version != _subgroupLoadVersion || SelectedGroup?.Id != groupId)
                return;

            Subgroups = new ObservableCollection<SubgroupDto>(subgroups);
            SelectedSubgroup = subgroups.FirstOrDefault(s => s.Id == subgroupId)
                               ?? Subgroups.FirstOrDefault();
            IsLessonBySubgroups = subgroupId.HasValue;
        }
        catch
        {
            if (version == _subgroupLoadVersion)
                Subgroups = new ObservableCollection<SubgroupDto>();
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        // Пользователь мог ввести название дисциплины и не выбрать подсказку.
        // Тогда закрепляем точное совпадение из справочника, а при неполном
        // вводе — просим выбрать дисциплину, чтобы не сохранить чужую.
        var typedDiscipline = DisciplineText?.Trim();
        if (!string.IsNullOrEmpty(typedDiscipline))
        {
            var match = Disciplines.FirstOrDefault(d =>
                string.Equals(d.NameDiscipline, typedDiscipline,
                    StringComparison.OrdinalIgnoreCase));

            // Введён индекс («мдк 02 02») или название с другими разделителями:
            // принимаем единственное совпадение после нормализации.
            if (match is null)
            {
                var normalized = SearchText.Normalize(typedDiscipline);
                var normalizedMatches = Disciplines
                    .Where(d => SearchText.Normalize(d.NameDiscipline) == normalized ||
                                SearchText.Normalize(d.Code) == normalized)
                    .ToList();

                if (normalizedMatches.Count == 1)
                    match = normalizedMatches[0];
            }

            if (match is not null)
            {
                SelectedDiscipline = match;
            }
            else if (SelectedDiscipline is null ||
                     !string.Equals(SelectedDiscipline.NameDiscipline, typedDiscipline,
                         StringComparison.OrdinalIgnoreCase))
            {
                SetError("Выберите дисциплину из списка.");
                return;
            }
        }

        if (SelectedGroup is null || SelectedLesson is null ||
            SelectedTeacher is null || SelectedCabinet is null)
        {
            SetError("Заполните все поля урока.");
            return;
        }

        if (SelectedDiscipline is null)
        {
            SetError("Выберите дисциплину из списка.");
            return;
        }

        // «Разговоры о важном» всегда проводятся для всей группы (M17).
        var useSubgroups = IsLessonBySubgroups && SelectedDiscipline.IsRv != true;

        if (useSubgroups && SelectedSubgroup is null)
        {
            SetError("Выберите подгруппу или отключите урок по подгруппам.");
            return;
        }

        IsSaving = true;
        SetError(null);
        SetConflict(null);
        SetStatus(null);

        var date = DateOnly.FromDateTime(SelectedDate?.DateTime ?? DateTime.Today);
        var requestedCount = _editingEntryId.HasValue
            ? 1
            : Math.Clamp((int)LessonCount, 1, 8);

        var startIndex = Lessons.IndexOf(SelectedLesson);
        var targetLessons = startIndex >= 0
            ? Lessons.Skip(startIndex).Take(requestedCount).ToList()
            : new List<ScheduleLessonDto> { SelectedLesson };

        var requests = targetLessons.Select(lesson => new ScheduleEntryRequest
        {
            Date = date,
            DayOfWeek = IsoDayOfWeek(SelectedDate?.Date ?? DateTime.Today),
            LessonId = lesson.Id,
            GroupId = SelectedGroup!.Id,
            SubgroupId = useSubgroups ? SelectedSubgroup?.Id : null,
            TeacherId = SelectedTeacher!.Id,
            CabinetId = SelectedCabinet!.Id,
            DisciplineId = SelectedDiscipline!.Id,
            SemesterNumber = CurrentSemester
        }).ToList();

        try
        {
            if (_editingEntryId.HasValue)
            {
                var result = await _api.UpdateScheduleEntryAsync(_editingEntryId.Value, requests[0]);
                if (result.Success)
                {
                    IsEditorOpen = false;
                    await LoadDayAsync();
                    SetStatus("Урок сохранён.");
                    return;
                }

                ShowSaveFailure(result, "Не удалось сохранить урок.");
                return;
            }

            var saved = 0;
            ScheduleSaveResult? failure = null;

            foreach (var request in requests)
            {
                var result = await _api.CreateScheduleEntryAsync(request);
                if (!result.Success)
                {
                    failure = result;
                    break;
                }

                saved++;
            }

            if (saved == requests.Count)
            {
                IsEditorOpen = false;
                await LoadDayAsync();
                SetStatus(saved == 1 ? "Урок сохранён." : $"Создано уроков: {saved}.");
                return;
            }

            if (saved > 0)
            {
                await LoadDayAsync();
                await LoadRemainingAsync();
                SetStatus($"Создано уроков: {saved} из {requests.Count}.");
            }

            ShowSaveFailure(failure, "Не удалось сохранить урок.");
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

    private void ShowSaveFailure(ScheduleSaveResult? result, string fallback)
    {
        if (result is { Conflicts.Count: > 0 })
            SetConflict(string.Join(Environment.NewLine, result.Conflicts));
        else
            SetError(result?.Error ?? fallback);
    }

    [RelayCommand]
    private void Cancel()
    {
        IsEditorOpen = false;
        _editingEntryId = null;
        _editingEntrySemester = null;
        _editingEntry = null;
        IsReplacementDialogOpen = false;
        OnPropertyChanged(nameof(IsEditingLesson));
        OnPropertyChanged(nameof(CanAssignReplacement));
        OnPropertyChanged(nameof(HasReplacement));
        SetError(null);
        SetConflict(null);
        SetReplacementError(null);
        TeacherAvailabilityMessage = null;
    }

    // --- M18: замена преподавателя ---

    /// <summary>
    /// В попап замены попадают все преподаватели, свободные в этом слоте
    /// (и не занятые экзаменом в этот день), а не только закреплённые за
    /// дисциплиной по нагрузке.
    /// </summary>
    [RelayCommand]
    private void OpenReplacementDialog()
    {
        if (!CanAssignReplacement || _editingEntry is null)
            return;

        var entry = _editingEntry;
        var pool = _allTeachers.Count > 0 ? _allTeachers : Teachers.ToList();
        var busy = FindBusyTeacherIds(entry);
        var candidates = pool
            .Where(t => t.Id != entry.TeacherId && !busy.Contains(t.Id))
            .ToList();
        ReplacementCandidates = new ObservableCollection<TeacherDto>(candidates);
        SelectedReplacementTeacher = candidates.FirstOrDefault(t =>
                                        t.Id == entry.ReplacementTeacherId)
                                    ?? candidates.FirstOrDefault();
        SetReplacementError(null);
        IsReplacementDialogOpen = true;
    }

    private HashSet<int> FindBusyTeacherIds(ScheduleEntryDto editedEntry)
    {
        var busy = new HashSet<int>();
        var date = ParseEntryDate(editedEntry);
        var lessonId = editedEntry.LessonId;

        foreach (var group in _day?.Groups ?? new List<CorpusScheduleGroupDto>())
        {
            foreach (var e in group.Entries ?? new List<ScheduleEntryDto>())
            {
                if (e.Id == editedEntry.Id || ParseEntryDate(e) != date)
                    continue;

                if (e.IsSpecial)
                {
                    // В день экзамена его преподаватель и ассистенты заняты.
                    if (string.Equals(e.SpecialKind, "Exam", StringComparison.OrdinalIgnoreCase))
                    {
                        if (e.TeacherId > 0)
                            busy.Add(e.TeacherId);
                        foreach (var assistantId in e.AssistantIds)
                            busy.Add(assistantId);
                    }

                    continue;
                }

                if (e.LessonId != lessonId)
                    continue;

                if (e.IsReplacement && e.ReplacementTeacherId is int replacementId &&
                    replacementId > 0)
                {
                    busy.Add(replacementId);
                }
                else if (e.TeacherId > 0)
                {
                    busy.Add(e.TeacherId);
                }
            }
        }

        return busy;
    }

    [RelayCommand]
    private void CancelReplacementDialog()
    {
        IsReplacementDialogOpen = false;
        SetReplacementError(null);
    }

    [RelayCommand]
    private async Task ConfirmReplacementAsync()
    {
        if (_editingEntry is null || !IsEditingLesson)
            return;

        var entry = _editingEntry;
        if (SelectedReplacementTeacher is null)
        {
            SetReplacementError("Выберите заменяющего преподавателя.");
            return;
        }

        if (SelectedReplacementTeacher.Id == entry.TeacherId)
        {
            SetReplacementError("Нельзя заменить преподавателя им же.");
            return;
        }

        IsSaving = true;
        SetReplacementError(null);
        SetConflict(null);
        SetStatus(null);

        try
        {
            var result = await _api.SetScheduleReplacementAsync(entry.Id, SelectedReplacementTeacher.Id);
            if (!result.Success)
            {
                SetReplacementError(result.Error ?? "Не удалось назначить замену.");
                return;
            }

            IsReplacementDialogOpen = false;
            IsEditorOpen = false;
            _editingEntry = null;
            _editingEntryId = null;
            _editingEntrySemester = null;
            await LoadDayAsync();
            await LoadRemainingAsync();
            SetStatus("Замена назначена.");
        }
        catch
        {
            SetReplacementError("Не удалось назначить замену. Проверьте подключение к API.");
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    private async Task RemoveReplacementAsync()
    {
        if (!HasReplacement || _editingEntry is null)
            return;

        var entry = _editingEntry;
        IsSaving = true;
        SetError(null);
        SetConflict(null);
        SetStatus(null);

        try
        {
            var result = await _api.RemoveScheduleReplacementAsync(entry.Id);
            if (!result.Success)
            {
                SetError(result.Error ?? "Не удалось снять замену.");
                return;
            }

            IsReplacementDialogOpen = false;
            IsEditorOpen = false;
            _editingEntry = null;
            _editingEntryId = null;
            _editingEntrySemester = null;
            await LoadDayAsync();
            await LoadRemainingAsync();
            SetStatus("Замена снята.");
        }
        catch
        {
            SetError("Не удалось снять замену. Проверьте подключение к API.");
        }
        finally
        {
            IsSaving = false;
        }
    }

    // --- Удаление урока ---

    [RelayCommand]
    private void RequestDeleteLesson()
    {
        if (!IsEditing || !_editingEntryId.HasValue)
            return;

        _deletingEntryId = _editingEntryId;
        _deletingSpecialEntryId = null;
        DeleteConfirmTitle = "Удалить урок?";
        var discipline = SelectedDiscipline?.NameDiscipline;
        DeleteSummary = string.IsNullOrWhiteSpace(discipline)
            ? $"Удалить урок: {EditorSubtitle}?"
            : $"Удалить «{discipline}»: {EditorSubtitle}?";

        IsDeleteConfirmOpen = true;
        SetDeleteError(null);
        SetError(null);
        SetConflict(null);
    }

    /// <summary>ПКМ по уроку или событию в сетке: удаление без открытия панели редактирования.</summary>
    internal void RequestDeleteCell(ScheduleEditorCellViewModel cell)
    {
        if (cell.Entry is null)
            return;

        if (cell.CanDeleteSpecial)
        {
            RequestDeleteSpecial(cell.Entry, cell.GroupId);
            return;
        }

        if (!cell.CanDelete)
            return;

        _deletingEntryId = cell.Entry.Id;
        _deletingSpecialEntryId = null;
        DeleteConfirmTitle = "Удалить урок?";
        var discipline = cell.Entry.Discipline;
        var where = $"{LessonLabel(cell.Lesson.Number)}, группа {cell.GroupNumber}";
        DeleteSummary = string.IsNullOrWhiteSpace(discipline)
            ? $"Удалить урок: {where}?"
            : $"Удалить «{discipline}»: {where}?";

        IsDeleteConfirmOpen = true;
        SetDeleteError(null);
        SetError(null);
        SetConflict(null);
    }

    private void RequestDeleteSpecial(ScheduleEntryDto entry, int groupId)
    {
        if (!entry.IsSpecial || entry.Id <= 0)
            return;

        _deletingEntryId = null;
        _deletingSpecialEntryId = entry.Id;
        _deletingSpecialGroupId = entry.GroupId > 0 ? entry.GroupId : groupId;
        _deletingSpecialKind = string.Equals(entry.SpecialKind, "Exam", StringComparison.OrdinalIgnoreCase)
            ? "Exam"
            : "Practice";
        _deletingSpecialPracticeType = _deletingSpecialKind == "Practice"
            ? entry.PracticeType
            : null;
        _deletingSpecialDate = ParseEntryDate(entry);
        DeleteConfirmTitle = _deletingSpecialKind == "Exam"
            ? "Удалить экзамен?"
            : "Удалить практику?";
        if (_deletingSpecialKind == "Exam")
        {
            var discipline = string.IsNullOrWhiteSpace(entry.Discipline)
                ? "экзамен"
                : $"экзамен «{entry.Discipline}»";
            DeleteSummary = $"Удалить {discipline}? Все его уроки в расписании группы будут освобождены.";
        }
        else
        {
            var type = string.IsNullOrWhiteSpace(entry.PracticeTypeName)
                ? "практику"
                : $"практику {entry.PracticeTypeName}";
            DeleteSummary = $"Удалить {type}? Все её уроки в расписании группы будут освобождены.";
        }

        IsDeleteConfirmOpen = true;
        SetDeleteError(null);
        SetError(null);
        SetConflict(null);
    }

    [RelayCommand]
    private async Task ConfirmDeleteLessonAsync()
    {
        if (_deletingSpecialEntryId is int specialEntryId)
        {
            await ConfirmDeleteSpecialAsync(specialEntryId);
            return;
        }

        if (!_deletingEntryId.HasValue)
        {
            IsDeleteConfirmOpen = false;
            return;
        }

        if (IsSaving)
            return;

        SetDeleteError(null);
        var entryId = _deletingEntryId.Value;
        IsSaving = true;
        try
        {
            var result = await _api.DeleteScheduleEntryAsync(entryId);
            if (!result.Success)
            {
                // Подтверждение остаётся открытым с текстом ошибки.
                SetDeleteError(result.Error ?? "Не удалось удалить урок.");
                return;
            }

            IsDeleteConfirmOpen = false;
            _deletingEntryId = null;
            if (_editingEntryId == entryId)
            {
                IsEditorOpen = false;
                _editingEntryId = null;
                _editingEntrySemester = null;
                _editingEntry = null;
                IsReplacementDialogOpen = false;
                _selectedCell = null;
                OnPropertyChanged(nameof(IsEditingLesson));
                OnPropertyChanged(nameof(CanAssignReplacement));
                OnPropertyChanged(nameof(HasReplacement));
            }

            await LoadDayAsync();
            await LoadRemainingAsync();
            SetStatus("Урок удалён.");
        }
        catch
        {
            SetDeleteError("Не удалось удалить урок. Проверьте подключение к API.");
        }
        finally
        {
            IsSaving = false;
        }
    }

    private async Task ConfirmDeleteSpecialAsync(int specialEntryId)
    {
        if (IsSaving)
            return;

        SetDeleteError(null);
        var kind = _deletingSpecialKind;
        IsSaving = true;
        try
        {
            var result = await _api.RemoveScheduleSpecialAsync(
                _deletingSpecialDate,
                _deletingSpecialGroupId,
                kind,
                _deletingSpecialPracticeType,
                specialEntryId);
            if (!result.Success)
            {
                // Форма подтверждения остаётся открытой, чтобы пользователь
                // увидел причину отказа и мог повторить или отменить действие.
                SetDeleteError(result.Error ?? "Не удалось удалить событие.");
                return;
            }

            IsDeleteConfirmOpen = false;
            _deletingSpecialEntryId = null;
            _deletingSpecialPracticeType = null;
            if (_editingSpecialEntryId == specialEntryId)
            {
                IsExamDialogOpen = false;
                IsPracticeDialogOpen = false;
                _editingSpecialEntryId = null;
                _editingSpecialEntry = null;
                IsEditingSpecial = false;
            }

            await LoadDayAsync();
            SetStatus(kind == "Exam"
                ? "Экзамен удалён из расписания."
                : "Практика удалена из расписания.");
        }
        catch
        {
            SetDeleteError("Не удалось удалить событие. Проверьте подключение к API.");
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    private void CancelDeleteLesson()
    {
        IsDeleteConfirmOpen = false;
        _deletingEntryId = null;
        _deletingSpecialEntryId = null;
        _deletingSpecialPracticeType = null;
        SetDeleteError(null);
        SetError(null);
        SetConflict(null);
    }

    // --- Копирование, вставка и «Продолжить» ---

    internal void CopyCell(ScheduleEditorCellViewModel cell)
    {
        _selectedCell = cell;

        if (cell.Entry is null)
        {
            SetError("В выбранной ячейке нет урока, копировать нечего.");
            return;
        }

        _clipboard = new ScheduleEntryRequest
        {
            DisciplineId = cell.Entry.DisciplineId,
            TeacherId = cell.Entry.TeacherId,
            CabinetId = cell.Entry.CabinetId,
            SubgroupId = cell.Entry.SubgroupId
        };
        _clipboardDescription = cell.Entry.HasSubgroup
            ? $"{cell.Entry.Discipline} {cell.Entry.SubgroupLabel} · {cell.Entry.Teacher}"
            : $"{cell.Entry.Discipline} · {cell.Entry.Teacher}";
        ClipboardSummary = _clipboardDescription;
        HasClipboard = true;

        SetError(null);
        SetStatus("Урок скопирован. Выберите свободную ячейку и нажмите «Вставить».");
    }

    internal void PasteCell(ScheduleEditorCellViewModel cell)
    {
        _selectedCell = cell;

        if (_clipboard is null)
        {
            SetError("Сначала скопируйте урок (Ctrl+C).");
            return;
        }

        if (cell.Entry is not null)
        {
            SetError("Ячейка уже занята. Выберите свободный урок для вставки.");
            return;
        }

        _pasteTarget = cell;
        PasteSummary =
            $"Вставить «{_clipboardDescription}» в {DateHeader}, " +
            $"{LessonLabel(cell.Lesson.Number)}, группа {cell.GroupNumber}?";
        IsPasteConfirmOpen = true;
        SetError(null);
        SetConflict(null);
    }

    [RelayCommand]
    private void CopySelected()
    {
        var cell = _selectedCell ?? FindSelectedCell();
        if (cell is not null)
            CopyCell(cell);
    }

    [RelayCommand]
    private void PasteSelected()
    {
        var cell = _selectedCell ?? FindSelectedCell();
        if (cell is not null)
            PasteCell(cell);
    }

    private ScheduleEditorCellViewModel? FindSelectedCell()
    {
        if (SelectedGroup is null || SelectedLesson is null)
            return null;

        return Rows.SelectMany(row => row.Cells)
            .FirstOrDefault(cell => cell.GroupId == SelectedGroup.Id &&
                                    cell.Lesson.Id == SelectedLesson.Id);
    }

    [RelayCommand]
    private async Task ConfirmPasteAsync()
    {
        if (_clipboard is null || _pasteTarget is null)
        {
            IsPasteConfirmOpen = false;
            return;
        }

        IsSaving = true;
        SetError(null);
        SetConflict(null);

        var target = _pasteTarget;
        var request = new ScheduleEntryRequest
        {
            Date = DateOnly.FromDateTime(SelectedDate?.DateTime ?? DateTime.Today),
            DayOfWeek = IsoDayOfWeek(SelectedDate?.Date ?? DateTime.Today),
            LessonId = target.Lesson.Id,
            GroupId = target.GroupId,
            SubgroupId = _clipboard.SubgroupId,
            TeacherId = _clipboard.TeacherId,
            CabinetId = _clipboard.CabinetId,
            DisciplineId = _clipboard.DisciplineId,
            SemesterNumber = ResolveSemesterForGroup(target.GroupId)
        };

        try
        {
            var result = await _api.CreateScheduleEntryAsync(request);
            if (!result.Success)
            {
                IsPasteConfirmOpen = false;
                ShowSaveFailure(result, "Не удалось вставить урок.");
                return;
            }

            IsPasteConfirmOpen = false;
            await LoadDayAsync();
            SetStatus("Урок вставлен.");
        }
        catch
        {
            IsPasteConfirmOpen = false;
            SetError("Не удалось вставить урок. Проверьте подключение к API.");
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    private void CancelPaste()
    {
        IsPasteConfirmOpen = false;
        _pasteTarget = null;
        SetError(null);
        SetConflict(null);
    }

    internal void ContinueCell(ScheduleEditorCellViewModel cell)
    {
        _selectedCell = cell;

        if (cell.Entry is null)
            return;

        var rowIndex = Rows
            .Select((row, index) => (row, index))
            .FirstOrDefault(item => item.row.Cells.Contains(cell))
            .index;

        ScheduleEditorCellViewModel? target = null;
        for (var index = rowIndex + 1; index < Rows.Count; index++)
        {
            target = Rows[index].Cells
                .FirstOrDefault(candidate => candidate.GroupId == cell.GroupId &&
                                             candidate.Entry is null);
            if (target is not null)
                break;
        }

        if (target is null)
        {
            SetError("Ниже нет свободного урока для этой группы.");
            return;
        }

        _ = ContinueAsync(cell, target);
    }

    private async Task ContinueAsync(
        ScheduleEditorCellViewModel source,
        ScheduleEditorCellViewModel target)
    {
        if (source.Entry is null)
            return;

        IsSaving = true;
        SetError(null);
        SetConflict(null);
        SetStatus(null);

        var request = new ScheduleEntryRequest
        {
            Date = DateOnly.FromDateTime(SelectedDate?.DateTime ?? DateTime.Today),
            DayOfWeek = IsoDayOfWeek(SelectedDate?.Date ?? DateTime.Today),
            LessonId = target.Lesson.Id,
            GroupId = source.GroupId,
            SubgroupId = source.Entry.SubgroupId,
            TeacherId = source.Entry.TeacherId,
            CabinetId = source.Entry.CabinetId,
            DisciplineId = source.Entry.DisciplineId,
            SemesterNumber = source.Entry.SemesterNumber
        };

        try
        {
            var result = await _api.CreateScheduleEntryAsync(request);
            if (!result.Success)
            {
                ShowSaveFailure(result, "Не удалось продолжить урок.");
                return;
            }

            await LoadDayAsync();
            SetStatus($"Урок продублирован на {LessonLabel(target.Lesson.Number)}.");
        }
        catch
        {
            SetError("Не удалось продолжить урок. Проверьте подключение к API.");
        }
        finally
        {
            IsSaving = false;
        }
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

    /// <summary>
    /// Подбирает для пустой ячейки дисциплину из учебного плана группы,
    /// у которой ещё остались часы в выбранном семестре.
    /// </summary>
    private async Task SelectDefaultDisciplineAsync(int groupId, int semester)
    {
        try
        {
            var plan = await _api.GetScheduleCurriculumAsync(groupId, semester);
            var candidate = plan?.Disciplines?
                .FirstOrDefault(d => d.Remaining > 0);

            if (candidate is null)
                return;

            // Пока план загружался, пользователь мог выбрать другую дисциплину
            // или закрыть редактор — тогда ничего не меняем.
            if (!IsEditorOpen || IsEditing || SelectedDiscipline is not null ||
                SelectedGroup?.Id != groupId || ResolveSemester(SelectedGroup, SelectedDateOrToday) != semester)
            {
                return;
            }

            SelectedDiscipline = FindDiscipline(candidate.DisciplineId);
        }
        catch
        {
            // План недоступен — оставляем поле пустым, пользователь выберет сам.
        }
    }

    private async Task LoadRemainingAsync()
    {
        if (SelectedGroup is null || SelectedDiscipline is null)
        {
            _remainingLoadVersion++;
            ShowRemainingIdle();
            return;
        }

        var version = ++_remainingLoadVersion;
        var groupId = SelectedGroup.Id;
        var disciplineId = SelectedDiscipline.Id;
        var semester = CurrentSemester;

        ShowRemainingLoading();

        try
        {
            var remaining = await _api.GetRemainingHoursAsync(groupId, disciplineId, semester);

            if (version != _remainingLoadVersion ||
                SelectedGroup?.Id != groupId ||
                SelectedDiscipline?.Id != disciplineId ||
                CurrentSemester != semester)
            {
                return;
            }

            ApplyRemaining(remaining);
        }
        catch
        {
            if (version == _remainingLoadVersion)
            {
                ShowRemainingNoPlan(
                    "Не удалось загрузить часы по учебному плану. " +
                    "Проверьте подключение к API и обновите страницу.");
            }
        }
    }

    private void ShowRemainingIdle()
    {
        HasRemainingInfo = true;
        IsRemainingLoading = false;
        IsRemainingNormal = false;
        IsRemainingWarning = false;
        IsRemainingExceeded = false;
        IsRemainingNoPlan = true;
        RemainingText = "Выберите дисциплину, чтобы увидеть часы по учебному плану.";
        RemainingPercentText = string.Empty;
        RemainingProgress = 0;
    }

    private void ShowRemainingLoading()
    {
        HasRemainingInfo = true;
        IsRemainingLoading = true;
        IsRemainingNormal = false;
        IsRemainingWarning = false;
        IsRemainingExceeded = false;
        IsRemainingNoPlan = true;
        RemainingText = "Загружаем часы по учебному плану…";
        RemainingPercentText = string.Empty;
        RemainingProgress = 0;
    }

    private void ApplyRemaining(RemainingHoursDto? remaining)
    {
        if (remaining is null)
        {
            ShowRemainingNoPlan("Не удалось получить данные учебного плана.");
            return;
        }

        // M17: «Разговоры о важном» вне учебного плана — лимита часов нет,
        // показываем только сколько уроков уже поставлено.
        if (remaining.IsRv)
        {
            var scheduledRv = Math.Max(0, remaining.Scheduled);
            HasRemainingInfo = true;
            IsRemainingLoading = false;
            IsRemainingNormal = false;
            IsRemainingWarning = false;
            IsRemainingExceeded = false;
            IsRemainingNoPlan = true;
            RemainingProgress = 0;
            RemainingPercentText = string.Empty;
            RemainingText =
                $"«Разговоры о важном» вне учебного плана · запланировано: {scheduledRv} ч · " +
                "лимит по часам не действует";
            return;
        }

        if (!remaining.HasPlan)
        {
            ShowRemainingNoPlan(
                "Для этой группы и семестра учебный план не найден — " +
                "ограничение по часам не действует.");
            return;
        }

        var planned = Math.Max(0, remaining.Planned);
        var scheduled = Math.Max(0, remaining.Scheduled);

        HasRemainingInfo = true;
        IsRemainingLoading = false;
        IsRemainingNoPlan = false;

        RemainingProgress = planned > 0
            ? Math.Clamp(scheduled * 100.0 / planned, 0, 100)
            : 100;
        RemainingPercentText = planned > 0
            ? $"{Math.Round(RemainingProgress)}%"
            : "—";

        IsRemainingExceeded = remaining.Remaining <= 0;
        IsRemainingWarning = !IsRemainingExceeded &&
                             RemainingProgress >= RemainingWarningThreshold;
        IsRemainingNormal = !IsRemainingExceeded && !IsRemainingWarning;

        if (planned == 0)
        {
            RemainingText =
                "На этот семестр часы не выделены — уроки будут отклонены.";
        }
        else if (remaining.Remaining < 0)
        {
            RemainingText =
                $"План: {planned} ч · запланировано: {scheduled} ч · " +
                $"перерасход: {-remaining.Remaining} ч";
        }
        else if (remaining.Remaining == 0)
        {
            RemainingText =
                $"План: {planned} ч · запланировано: {scheduled} ч · лимит исчерпан";
        }
        else
        {
            RemainingText =
                $"План: {planned} ч · запланировано: {scheduled} ч · " +
                $"осталось: {remaining.Remaining} ч ({remaining.LessonsRemaining} ур.)";
        }
    }

    private void ShowRemainingNoPlan(string message)
    {
        HasRemainingInfo = true;
        IsRemainingLoading = false;
        IsRemainingNormal = false;
        IsRemainingWarning = false;
        IsRemainingExceeded = false;
        IsRemainingNoPlan = true;
        RemainingText = message;
        RemainingPercentText = string.Empty;
        RemainingProgress = 0;
    }

    // --- Генератор черновика ---

    [RelayCommand]
    private void OpenGenerator()
    {
        GeneratorGroup = SelectedGroup ?? Groups.FirstOrDefault();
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
                GeneratorGroup.Id, GeneratorSemester, SelectedDate?.Date);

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
            Date = lesson.Date,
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
            var savedCount = lessons.Count;

            IsGeneratorOpen = false;

            _suppressReload = true;
            if (group is not null)
                SelectedGroup = group;
            _suppressReload = false;

            await LoadDayAsync();
            await LoadRemainingAsync();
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

    // --- Навигация по дням ---

    [RelayCommand]
    private void PreviousDay() => SelectedDate = (SelectedDate ?? DateTimeOffset.Now).AddDays(-1);

    [RelayCommand]
    private void NextDay() => SelectedDate = (SelectedDate ?? DateTimeOffset.Now).AddDays(1);

    [RelayCommand]
    private void Today() => SelectedDate = DateTimeOffset.Now.Date;

    [RelayCommand]
    private async Task RefreshAsync()
    {
        _plansByGroup.Clear();
        await LoadDayAsync();
        await LoadRemainingAsync();
    }

    partial void OnSelectedCorpusChanged(CorpusDto? value)
    {
        if (_suppressReload || value is null)
            return;

        _ = LoadCorpusAsync(value.Id);
    }

    partial void OnSelectedDisciplineChanged(DisciplineDto? value)
    {
        if (!_syncingDisciplineText)
        {
            var name = value?.NameDiscipline ?? string.Empty;
            if (!string.Equals(DisciplineText, name, StringComparison.Ordinal))
            {
                _syncingDisciplineText = true;
                DisciplineText = name;
                _syncingDisciplineText = false;
            }
        }

        if (value is not null)
        {
            IsDisciplineSuggestionsOpen = false;
            DisciplineSuggestions = new ObservableCollection<DisciplineDto>();
        }

        if (!IsEditing && value?.IsSubgrouped == true)
        {
            IsLessonBySubgroups = true;
            SelectedSubgroup ??= Subgroups.FirstOrDefault();
            if (SelectedGroup is not null && Subgroups.Count == 0)
                _ = LoadSubgroupsAsync(SelectedGroup.Id);
        }

        if (_suppressTeacherReload && _suppressReload)
            return;

        if (!_suppressTeacherReload)
            _ = LoadTeachersAsync(value?.Id);

        if (_suppressReload)
            return;

        if (value is null)
        {
            ShowRemainingIdle();
            return;
        }

        _ = LoadRemainingAsync();
    }

    partial void OnDisciplineTextChanged(string value)
    {
        if (!_syncingDisciplineText)
            UpdateDisciplineSuggestions(value);

        if (_syncingDisciplineText)
            return;

        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            // Поле очищено — снимаем прежний выбор дисциплины.
            if (SelectedDiscipline is not null)
                SelectedDiscipline = null;
            return;
        }

        // Точное совпадение названия закрепляет выбор, даже если пользователь
        // не кликнул подсказку.
        var exact = Disciplines.FirstOrDefault(d =>
            string.Equals(d.NameDiscipline, text, StringComparison.OrdinalIgnoreCase));

        if (exact is null || ReferenceEquals(exact, SelectedDiscipline))
            return;

        _syncingDisciplineText = true;
        SelectedDiscipline = exact;
        _syncingDisciplineText = false;
    }

    private void UpdateDisciplineSuggestions(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            DisciplineSuggestions = new ObservableCollection<DisciplineDto>();
            IsDisciplineSuggestionsOpen = false;
            return;
        }

        var matches = _allDisciplines
            .Where(d => SearchText.Matches(query, d.NameDiscipline, d.Code))
            .Take(12)
            .ToList();

        DisciplineSuggestions = new ObservableCollection<DisciplineDto>(matches);
        IsDisciplineSuggestionsOpen = matches.Count > 0;
    }

    [RelayCommand]
    private void SelectDisciplineSuggestion(DisciplineDto? discipline)
    {
        if (discipline is null)
            return;

        _syncingDisciplineText = true;
        DisciplineText = discipline.NameDiscipline;
        SelectedDiscipline = discipline;
        _syncingDisciplineText = false;
        IsDisciplineSuggestionsOpen = false;
        DisciplineSuggestions = new ObservableCollection<DisciplineDto>();
    }

    [RelayCommand]
    private void CloseDisciplineSuggestions()
    {
        IsDisciplineSuggestionsOpen = false;
    }

    partial void OnSelectedGroupChanged(GroupDto? value)
    {
        if (_suppressReload)
            return;

        if (value is not null)
            _ = LoadSubgroupsAsync(value.Id);

        if (_suppressTeacherReload || SelectedDiscipline is null)
            return;

        // При смене группы меняются и допуск преподавателей, и часы плана.
        _ = LoadTeachersAsync(SelectedDiscipline.Id);
        _ = LoadRemainingAsync();
    }

    private async Task LoadTeachersAsync(int? disciplineId)
    {
        if (!disciplineId.HasValue)
        {
            TeacherAvailabilityMessage = null;
            return;
        }

        var isRv = SelectedDiscipline?.IsRv == true;
        var subgroupId = IsLessonBySubgroups && !isRv ? SelectedSubgroup?.Id : null;
        var lessonType = IsLessonBySubgroups && !isRv ? "Practice" : "Theory";

        // Пока подгруппа ещё не загружена, не запрашиваем практику всей
        // группы: список обновится, когда подгруппа будет выбрана.
        if (IsLessonBySubgroups && !isRv && !subgroupId.HasValue)
            return;

        var version = ++_teacherLoadVersion;
        List<TeacherDto>? teachers;
        try
        {
            teachers = await _api.GetTeachersAsync(
                disciplineId.Value, SelectedGroup?.Id, subgroupId, lessonType,
                CurrentSemester);
        }
        catch
        {
            return;
        }

        // Пока шёл запрос, могли выбрать другую группу или дисциплину.
        if (version != _teacherLoadVersion || teachers is null)
            return;

        // Сервер отдаёт только преподавателей, закреплённых за этим видом
        // занятия и подгруппой. Пустой список значит, что подходящих
        // преподавателей нет, — показываем понятное сообщение и сбрасываем выбор.
        if (teachers.Count == 0)
        {
            // M17: «Разговоры о важном» ведёт только классный руководитель.
            if (SelectedDiscipline?.IsRv == true)
            {
                TeacherAvailabilityMessage = SelectedGroup is null
                    ? "Выберите группу: преподавателя определяет классный руководитель."
                    : $"У группы {SelectedGroup.NumberGroup} не назначен классный руководитель. " +
                      "Назначьте его в разделе «Классные руководители».";
            }
            else
            {
                var scope = IsLessonBySubgroups
                    ? $"практике подгруппы {SelectedSubgroup?.NumberSubgroup}".TrimEnd()
                    : "теории для всей группы";
                TeacherAvailabilityMessage =
                    $"Преподаватель не закреплён в нагрузке по {scope} " +
                    $"в семестре {CurrentSemester}. " +
                    "Добавьте преподавателя в разделе «Нагрузка».";
            }
        }
        else
        {
            TeacherAvailabilityMessage = null;
        }

        var current = SelectedTeacher;
        Teachers = new ObservableCollection<TeacherDto>(teachers);
        SelectedTeacher = current is not null && teachers.Any(t => t.Id == current.Id)
            ? teachers.First(t => t.Id == current.Id)
            : teachers.FirstOrDefault();
    }

    partial void OnSelectedDateChanged(DateTimeOffset? value)
    {
        UpdateDateHeader();
        OnPropertyChanged(nameof(GeneratorSemester));

        if (_suppressReload)
            return;

        _ = ReloadForSelectedDateAsync();
    }

    /// <summary>
    /// Дата определяет семестр группы (до Нового года — нечётный, после —
    /// чётный), поэтому после загрузки дня пересчитываем планы, доступные
    /// практики/экзамены, часы и преподавателей.
    /// </summary>
    private async Task ReloadForSelectedDateAsync()
    {
        await LoadDayAsync();

        if (!IsEditorOpen || SelectedGroup is null)
            return;

        if (SelectedDiscipline is not null)
        {
            _ = LoadTeachersAsync(SelectedDiscipline.Id);
            await LoadRemainingAsync();
        }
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
        OnPropertyChanged(nameof(ShowPanelError));
    }

    private void SetExamError(string? message)
    {
        ExamError = message;
        OnPropertyChanged(nameof(HasExamError));
    }

    private void SetPracticeError(string? message)
    {
        PracticeError = message;
        OnPropertyChanged(nameof(HasPracticeError));
    }

    private void SetReplacementError(string? message)
    {
        ReplacementError = message;
        OnPropertyChanged(nameof(HasReplacementError));
    }

    private void SetDeleteError(string? message)
    {
        DeleteError = message;
        OnPropertyChanged(nameof(HasDeleteError));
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

    /// <summary>Дата редактора; если не выбрана — сегодняшняя.</summary>
    private DateTime SelectedDateOrToday => SelectedDate?.Date ?? DateTime.Today;

    /// <summary>
    /// Семестр текущего редактора: у существующего урока сохраняется его
    /// привязка, у нового она определяется курсом группы и выбранной датой
    /// (до Нового года — нечётный семестр, после — чётный).
    /// </summary>
    private int CurrentSemester =>
        _editingEntryId.HasValue && _editingEntrySemester is >= 1 and <= 8
            ? _editingEntrySemester.Value
            : ResolveSemester(SelectedGroup, SelectedDateOrToday);

    /// <summary>
    /// Семестр курса на дату: сентябрь–декабрь — первая половина учебного года
    /// (1 курс — 1 семестр, 2 курс — 3 и т. д.), январь–август — вторая
    /// половина (1 курс — 2 семестр, 2 курс — 4 и т. д.). Всего 8 семестров.
    /// </summary>
    internal static int ResolveSemesterForCourse(int course, DateTime? date = null)
    {
        if (course <= 0)
            course = 1;

        var month = (date ?? DateTime.Today).Month;
        var semester = month is >= 9 and <= 12
            ? 2 * (course - 1) + 1
            : 2 * course;

        return Math.Clamp(semester, 1, 8);
    }

    internal static int ResolveSemester(GroupDto? group, DateTime? date = null)
    {
        if (group is null)
            return 1;

        var course = ParseCourseNumber(group.CourseName);
        if (course <= 0)
            course = group.CourseId;

        return ResolveSemesterForCourse(course, date);
    }

    private int ResolveSemesterForGroup(int groupId) =>
        ResolveSemesterForGroupId(groupId);

    private int ResolveSemesterForGroupId(int groupId, string? courseName = null)
    {
        var date = SelectedDateOrToday;
        var group = Groups.FirstOrDefault(g => g.Id == groupId);
        if (group is not null)
            return ResolveSemester(group, date);

        if (SelectedGroup?.Id == groupId)
            return ResolveSemester(SelectedGroup, date);

        if (!string.IsNullOrWhiteSpace(courseName))
        {
            return ResolveSemester(new GroupDto
            {
                Id = groupId,
                CourseName = courseName
            }, date);
        }

        var column = GroupColumns.FirstOrDefault(c => c.GroupId == groupId);
        if (column is not null && !string.IsNullOrWhiteSpace(column.CourseName))
        {
            return ResolveSemester(new GroupDto
            {
                Id = groupId,
                CourseName = column.CourseName
            }, date);
        }

        return 1;
    }

    // --- Учебные планы групп для практик и экзаменов ---

    private async Task LoadPlansForDayAsync(CorpusScheduleDto? day)
    {
        if (day?.Groups is not { Count: > 0 } groups)
            return;

        var tasks = groups.Select(async group =>
        {
            var semester = ResolveSemesterForGroupId(group.GroupId, group.CourseName);
            var key = (group.GroupId, semester);
            if (_plansByGroup.ContainsKey(key))
                return;

            ScheduleCurriculumDto? plan;
            try
            {
                plan = await _api.GetScheduleCurriculumAsync(group.GroupId, semester);
            }
            catch
            {
                plan = null;
            }

            _plansByGroup[key] = plan;
        });

        await Task.WhenAll(tasks);
    }

    private ScheduleCurriculumDto? GetCachedPlan(int groupId, int semester) =>
        _plansByGroup.TryGetValue((groupId, semester), out var plan) ? plan : null;

    private static bool IsSpecialOfKind(ScheduleEntryDto entry, string kind) =>
        entry.IsSpecial &&
        string.Equals(entry.SpecialKind, kind, StringComparison.OrdinalIgnoreCase);

    private DateOnly ParseEntryDate(ScheduleEntryDto entry)
    {
        if (DateOnly.TryParseExact(entry.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var exact))
        {
            return exact;
        }

        if (DateTime.TryParse(entry.Date, CultureInfo.InvariantCulture, DateTimeStyles.None,
                out var parsed))
        {
            return DateOnly.FromDateTime(parsed);
        }

        return DateOnly.FromDateTime(SelectedDate?.Date ?? DateTime.Today);
    }

    private static int ParseCourseNumber(string? courseName)
    {
        if (string.IsNullOrWhiteSpace(courseName))
            return 0;

        var match = System.Text.RegularExpressions.Regex.Match(courseName, @"\d+");
        return match.Success &&
               int.TryParse(match.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number
            : 0;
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
    public string CourseName { get; init; } = string.Empty;

    /// <summary>У группы найден учебный план для текущего семестра.</summary>
    public bool HasPlan { get; init; }
    public bool HasUpPractice { get; init; }
    public bool HasPpPractice { get; init; }
    public bool HasPpdPractice { get; init; }
    public bool HasPractices => HasUpPractice || HasPpPractice || HasPpdPractice;
    public bool HasExams { get; init; }

    /// <summary>В этот день у группы уже есть практика/экзамен — можно убрать.</summary>
    public bool CanRemovePractice { get; init; }
    public bool CanRemoveExam { get; init; }

    public IRelayCommand<string>? PlacePracticeCommand { get; init; }
    public IRelayCommand? PlaceExamCommand { get; init; }
    public IRelayCommand? RemovePracticeCommand { get; init; }
    public IRelayCommand? RemoveExamCommand { get; init; }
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
    public ScheduleEditorCellViewModel(
        Action<ScheduleEditorCellViewModel> select,
        Action<ScheduleEditorCellViewModel, ScheduleEntryDto> selectEntry,
        Action<ScheduleEditorCellViewModel> copy,
        Action<ScheduleEditorCellViewModel> paste,
        Action<ScheduleEditorCellViewModel> continueLesson,
        Action<ScheduleEditorCellViewModel> requestDelete)
    {
        SelectCommand = new RelayCommand(() => select(this));
        CopyCommand = new RelayCommand(() => copy(this));
        PasteCommand = new RelayCommand(() => paste(this));
        ContinueCommand = new RelayCommand(() => continueLesson(this));
        DeleteCommand = new RelayCommand(() => requestDelete(this), () => CanDelete || CanDeleteSpecial);
        _selectEntry = selectEntry;
    }

    private readonly Action<ScheduleEditorCellViewModel, ScheduleEntryDto> _selectEntry;

    public int DayOfWeek { get; init; }
    public string Date { get; init; } = string.Empty;
    public int GroupId { get; init; }
    public string GroupNumber { get; init; } = string.Empty;
    public ScheduleLessonDto Lesson { get; init; } = new();
    public ScheduleEntryDto? Entry { get; init; }
    public IReadOnlyList<ScheduleEntryDto> Entries { get; init; } = Array.Empty<ScheduleEntryDto>();
    public IRelayCommand SelectCommand { get; }
    public IRelayCommand CopyCommand { get; }
    public IRelayCommand PasteCommand { get; }
    public IRelayCommand ContinueCommand { get; }
    public IRelayCommand DeleteCommand { get; }

    /// <summary>Удалить из ПКМ можно только одиночный обычный урок из расписания.</summary>
    public bool CanDelete => HasEntry && Entries.Count == 1 &&
                             Entry is { IsSpecial: false, Id: > 0 };

    /// <summary>Из ПКМ можно удалить одиночное особое событие (практику или экзамен).</summary>
    public bool CanDeleteSpecial => HasEntry && Entries.Count == 1 &&
                                    Entry is { IsSpecial: true, Id: > 0 };

    /// <summary>Особое событие открывается на редактирование, а не в форму урока.</summary>
    public bool IsSpecialEntry => Entry is { IsSpecial: true };

    /// <summary>Подпись ПКМ-пункта удаления особого события.</summary>
    public string DeleteSpecialLabel =>
        string.Equals(Entry?.SpecialKind, "Exam", StringComparison.OrdinalIgnoreCase)
            ? "Удалить экзамен"
            : "Удалить практику";

    public bool CanEditLesson => HasEntry && Entry is { IsSpecial: false };

    public IReadOnlyList<ScheduleEditorEntryViewModel> EntryLines { get; private set; } =
        Array.Empty<ScheduleEditorEntryViewModel>();

    public void InitializeEntryLines() =>
        EntryLines = Entries
            .Select(entry => new ScheduleEditorEntryViewModel(
                entry,
                new RelayCommand(() => _selectEntry(this, entry))))
            .ToList();

    public bool HasEntry => Entries.Count > 0;
    public bool HasMultipleEntries => Entries.Count > 1;
    public bool IsReplacement => Entry?.IsReplacement == true;
    public string Discipline => Entry?.Discipline ?? string.Empty;
    public string Teacher => Entry?.Teacher ?? string.Empty;
    public string CabinetLabel => Entry?.CabinetLabel ?? string.Empty;
    public string Background => HasEntry
        ? IsReplacement ? "#FFF3E6" : "#F4FAF8"
        : "#FFFFFF";
    public string BorderBrush => HasEntry
        ? IsReplacement ? "#D98032" : "#CFE6DF"
        : "#E2ECE9";
    public string EmptyText => "+";
    public string Tooltip => HasEntry
        ? IsReplacement
            ? "Изменено (замена) · правый клик — копировать или удалить"
            : "Изменить урок · правый клик — копировать или удалить"
        : "Добавить урок";
}

/// <summary>Строка урока внутри ячейки: для подгрупп показываем обе параллельные пары.</summary>
public sealed class ScheduleEditorEntryViewModel
{
    public const string ReplacementColor = "#D98032";

    public ScheduleEditorEntryViewModel(ScheduleEntryDto entry, IRelayCommand selectCommand)
    {
        Entry = entry;
        SelectCommand = selectCommand;
    }

    public ScheduleEntryDto Entry { get; }
    public IRelayCommand SelectCommand { get; }
    public string Discipline => Entry.DisciplineWithSubgroup;
    public string Teacher => Entry.DisplayTeacher;
    public bool IsReplacement => Entry.IsReplacement;
    public string TeacherBrush => Entry.IsReplacement ? ReplacementColor : "#6B7B78";
    public string AssistantLine => Entry.AssistantLine;
    public bool HasAssistants => Entry.Assistants.Count > 0;
    public string CabinetLabel => Entry.CabinetLabel;
    public bool HasSubgroup => Entry.HasSubgroup;
}

/// <summary>Вариант ассистента экзамена с флажком выбора (M18).</summary>
public sealed partial class PracticeTypeOptionViewModel : ObservableObject
{
    public string PracticeType { get; init; } = string.Empty;
    public string DisplayLabel { get; init; } = string.Empty;
}

public sealed partial class ExamAssistantOptionViewModel : ObservableObject
{
    public ExamAssistantOptionViewModel(TeacherDto teacher)
    {
        Teacher = teacher;
    }

    public TeacherDto Teacher { get; }
    public string FullName => Teacher.FullName;
    [ObservableProperty] private bool _isSelected;
}
