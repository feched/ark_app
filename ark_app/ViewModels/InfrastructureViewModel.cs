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

/// <summary>Инфраструктура: корпуса, кабинеты и звонки по корпусам.</summary>
public partial class InfrastructureViewModel : AdminPageViewModelBase
{
    private readonly IApiClient _api;

    [ObservableProperty] private ObservableCollection<BuildingDto> _buildings = new();
    [ObservableProperty] private ObservableCollection<BuildingDto> _selectedBuildings = new();
    [ObservableProperty] private ObservableCollection<CabinetDto> _cabinets = new();
    [ObservableProperty] private ObservableCollection<CabinetDto> _selectedCabinets = new();
    [ObservableProperty] private ObservableCollection<LessonTimeDto> _lessons = new();
    [ObservableProperty] private ObservableCollection<LessonTimeDto> _selectedLessons = new();
    [ObservableProperty] private ObservableCollection<CabinetTypeDto> _cabinetTypes = new();

    // Корпуса
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedBuilding))]
    private BuildingDto? _selectedBuilding;
    [ObservableProperty] private bool _isBuildingEditorOpen;
    [ObservableProperty] private int? _editingBuildingId;
    [ObservableProperty] private string _buildingName = string.Empty;
    [ObservableProperty] private string _buildingDescription = string.Empty;

    // Кабинеты
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedCabinet))]
    private CabinetDto? _selectedCabinet;
    [ObservableProperty] private bool _isCabinetEditorOpen;
    [ObservableProperty] private int? _editingCabinetId;
    [ObservableProperty] private string _cabinetNumber = string.Empty;
    [ObservableProperty] private BuildingDto? _cabinetBuilding;
    [ObservableProperty] private CabinetTypeDto? _cabinetType;

    // Звонки
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedLesson))]
    private LessonTimeDto? _selectedLesson;
    [ObservableProperty] private bool _isLessonEditorOpen;
    [ObservableProperty] private int? _editingLessonId;
    [ObservableProperty] private string _lessonNumber = string.Empty;
    [ObservableProperty] private string _lessonStart = "09:00";
    [ObservableProperty] private string _lessonEnd = "09:45";

    // Ползунки времени урока: значения в минутах от полуночи (шаг 5 минут).
    [ObservableProperty] private double _lessonStartMinutes = 9 * 60;
    [ObservableProperty] private double _lessonEndMinutes = 9 * 60 + 45;
    [ObservableProperty] private BuildingDto? _lessonBuilding;

    // Защита от рекурсии при синхронизации текстовых полей и ползунков.
    private bool _isLessonTimeSync;

    public bool HasSelectedBuilding => SelectedBuilding is not null;
    public bool HasSelectedCabinet => SelectedCabinet is not null;
    public bool HasSelectedLesson => SelectedLesson is not null;
    public bool HasSelectedBuildings => SelectedBuildings.Count > 0;
    public bool HasSelectedCabinets => SelectedCabinets.Count > 0;
    public bool HasSelectedLessons => SelectedLessons.Count > 0;

    /// <summary>Крупная подпись времени начала (ползунок и заголовок карточки).</summary>
    public string LessonStartLabel => string.IsNullOrWhiteSpace(LessonStart) ? "—" : LessonStart;

    /// <summary>Крупная подпись времени окончания.</summary>
    public string LessonEndLabel => string.IsNullOrWhiteSpace(LessonEnd) ? "—" : LessonEnd;

    /// <summary>Подсказка о длительности урока и о неверном порядке времени.</summary>
    public string LessonDurationLabel
    {
        get
        {
            if (!TimeInputFormatter.TryParse(LessonStart, out var start) ||
                !TimeInputFormatter.TryParse(LessonEnd, out var end))
                return "Укажите время начала и окончания";
            if (end <= start)
                return "Окончание должно быть позже начала";

            var total = (int)(end - start).TotalMinutes;
            var hours = total / 60;
            var minutes = total % 60;
            if (hours > 0)
                return minutes > 0
                    ? $"Длительность: {hours} ч {minutes} мин"
                    : $"Длительность: {hours} ч";
            return $"Длительность: {minutes} мин";
        }
    }

    /// <summary>Истина, когда оба времени корректны, но окончание не позже начала.</summary>
    public bool HasInvalidLessonDuration =>
        TimeInputFormatter.TryParse(LessonStart, out var start) &&
        TimeInputFormatter.TryParse(LessonEnd, out var end) &&
        end <= start;

    public InfrastructureViewModel(IApiClient api)
    {
        _api = api;
        SelectedBuildings.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasSelectedBuildings));
        SelectedCabinets.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasSelectedCabinets));
        SelectedLessons.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasSelectedLessons));
        _ = LoadAsync();
    }

    partial void OnCabinetNumberChanged(string value)
    {
        // Допускаем не только цифры, но и тире, дробь и буквы:
        // кабинеты бывают «2-4», «12а», «1/2».
        var normalized = (value ?? string.Empty)
            .Replace('–', '-')
            .Replace('—', '-')
            .Replace('−', '-');

        var filtered = new string(normalized
            .Where(ch => char.IsLetterOrDigit(ch) ||
                         ch is '-' or '/' or '.' or ' ' or '№')
            .ToArray());

        if (!string.Equals(filtered, value, System.StringComparison.Ordinal))
            CabinetNumber = filtered;
    }

    partial void OnLessonStartChanged(string value)
    {
        // Маска времени: только цифры, двоеточие подставляется автоматически.
        var formatted = TimeInputFormatter.Format(value);
        if (!string.Equals(formatted, value, StringComparison.Ordinal))
        {
            LessonStart = formatted;
            return;
        }

        SyncLessonStartSliderFromText(formatted);
        NotifyLessonTimeLabels();
    }

    partial void OnLessonEndChanged(string value)
    {
        var formatted = TimeInputFormatter.Format(value);
        if (!string.Equals(formatted, value, StringComparison.Ordinal))
        {
            LessonEnd = formatted;
            return;
        }

        SyncLessonEndSliderFromText(formatted);
        NotifyLessonTimeLabels();
    }

    partial void OnLessonStartMinutesChanged(double value)
    {
        if (_isLessonTimeSync)
            return;

        ApplyLessonStartFromSlider(value);
        NotifyLessonTimeLabels();
    }

    partial void OnLessonEndMinutesChanged(double value)
    {
        if (_isLessonTimeSync)
            return;

        ApplyLessonEndFromSlider(value);
        NotifyLessonTimeLabels();
    }

    /// <summary>Двигает ползунок начала, когда время набрано в текстовом поле.</summary>
    private void SyncLessonStartSliderFromText(string text)
    {
        if (_isLessonTimeSync)
            return;
        if (!TimeInputFormatter.TryParseMinutes(text, out var minutes))
            return;
        if (Math.Abs(LessonStartMinutes - minutes) < 0.001)
            return;

        _isLessonTimeSync = true;
        try
        {
            LessonStartMinutes = minutes;
        }
        finally
        {
            _isLessonTimeSync = false;
        }
    }

    /// <summary>Двигает ползунок окончания, когда время набрано в текстовом поле.</summary>
    private void SyncLessonEndSliderFromText(string text)
    {
        if (_isLessonTimeSync)
            return;
        if (!TimeInputFormatter.TryParseMinutes(text, out var minutes))
            return;
        if (Math.Abs(LessonEndMinutes - minutes) < 0.001)
            return;

        _isLessonTimeSync = true;
        try
        {
            LessonEndMinutes = minutes;
        }
        finally
        {
            _isLessonTimeSync = false;
        }
    }

    /// <summary>Обновляет текст начала при движении ползунка (шаг 5 минут).</summary>
    private void ApplyLessonStartFromSlider(double value)
    {
        var snapped = TimeInputFormatter.SnapMinutes(value, TimeInputFormatter.SliderStepMinutes);
        var text = TimeInputFormatter.FormatMinutes(snapped);

        _isLessonTimeSync = true;
        try
        {
            if (Math.Abs(LessonStartMinutes - snapped) > 0.001)
                LessonStartMinutes = snapped;
            if (!string.Equals(LessonStart, text, StringComparison.Ordinal))
                LessonStart = text;
        }
        finally
        {
            _isLessonTimeSync = false;
        }
    }

    /// <summary>Обновляет текст окончания при движении ползунка (шаг 5 минут).</summary>
    private void ApplyLessonEndFromSlider(double value)
    {
        var snapped = TimeInputFormatter.SnapMinutes(value, TimeInputFormatter.SliderStepMinutes);
        var text = TimeInputFormatter.FormatMinutes(snapped);

        _isLessonTimeSync = true;
        try
        {
            if (Math.Abs(LessonEndMinutes - snapped) > 0.001)
                LessonEndMinutes = snapped;
            if (!string.Equals(LessonEnd, text, StringComparison.Ordinal))
                LessonEnd = text;
        }
        finally
        {
            _isLessonTimeSync = false;
        }
    }

    /// <summary>Обновляет подписи и подсказку о длительности после смены времени.</summary>
    private void NotifyLessonTimeLabels()
    {
        OnPropertyChanged(nameof(LessonStartLabel));
        OnPropertyChanged(nameof(LessonEndLabel));
        OnPropertyChanged(nameof(LessonDurationLabel));
        OnPropertyChanged(nameof(HasInvalidLessonDuration));
    }

    /// <summary>
    /// Устанавливает время начала и окончания вместе с ползунками.
    /// Нужна при открытии редактора, когда новый текст совпадает с прежним.
    /// </summary>
    private void SetLessonTime(string start, string end)
    {
        LessonStart = start;
        LessonEnd = end;

        var startText = TimeInputFormatter.Format(start);
        var endText = TimeInputFormatter.Format(end);

        _isLessonTimeSync = true;
        try
        {
            LessonStartMinutes = TimeInputFormatter.TryParseMinutes(startText, out var startMinutes)
                ? startMinutes
                : 9 * 60;
            LessonEndMinutes = TimeInputFormatter.TryParseMinutes(endText, out var endMinutes)
                ? endMinutes
                : 9 * 60 + 45;
        }
        finally
        {
            _isLessonTimeSync = false;
        }

        NotifyLessonTimeLabels();
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true;
        try
        {
            var buildings = await _api.GetBuildingsAsync() ?? new();
            var cabinets = await _api.GetCabinetsAsync() ?? new();
            var lessons = await _api.GetLessonTimesAsync() ?? new();
            var cabinetTypes = await _api.GetCabinetTypesAsync() ?? new();

            Buildings.Clear();
            foreach (var building in buildings)
                Buildings.Add(building);

            Cabinets.Clear();
            foreach (var cabinet in cabinets)
                Cabinets.Add(cabinet);

            Lessons.Clear();
            foreach (var lesson in lessons)
                Lessons.Add(lesson);

            CabinetTypes.Clear();
            foreach (var type in cabinetTypes)
                CabinetTypes.Add(type);

            SelectedBuilding = null;
            SelectedCabinet = null;
            SelectedLesson = null;
        }
        finally
        {
            IsBusy = false;
        }
    }

    // --- Корпуса ---

    [RelayCommand]
    private void AddBuilding()
    {
        ErrorMessage = null;
        EditingBuildingId = null;
        BuildingName = string.Empty;
        BuildingDescription = string.Empty;
        IsBuildingEditorOpen = true;
    }

    [RelayCommand]
    private void EditBuilding()
    {
        if (SelectedBuilding is null)
            return;

        ErrorMessage = null;
        EditingBuildingId = SelectedBuilding.Id;
        BuildingName = SelectedBuilding.NameCorpus;
        BuildingDescription = SelectedBuilding.Description ?? string.Empty;
        IsBuildingEditorOpen = true;
    }

    [RelayCommand]
    private void CancelBuilding() => IsBuildingEditorOpen = false;

    [RelayCommand]
    private async Task SaveBuildingAsync()
    {
        if (string.IsNullOrWhiteSpace(BuildingName))
        {
            ErrorMessage = "Название корпуса обязательно";
            return;
        }

        var request = new CorpusRequest
        {
            NameCorpus = BuildingName.Trim(),
            Description = string.IsNullOrWhiteSpace(BuildingDescription) ? null : BuildingDescription.Trim()
        };

        var result = EditingBuildingId.HasValue
            ? await _api.UpdateBuildingAsync(EditingBuildingId.Value, request)
            : await _api.CreateBuildingAsync(request);

        if (!result.Success)
        {
            ErrorMessage = result.Error;
            return;
        }

        IsBuildingEditorOpen = false;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task DeleteBuildingAsync()
    {
        var targets = SelectedBuildings.Count > 0
            ? SelectedBuildings.ToList()
            : SelectedBuilding is null
                ? new List<BuildingDto>()
                : new List<BuildingDto> { SelectedBuilding };

        if (targets.Count == 0)
            return;

        if (targets.Count > 1)
        {
            await RequestDeleteManyAsync(
                "Корпуса",
                targets.Select(building => building.NameCorpus).ToList(),
                () => DeleteManyAsync(
                    targets.Select(building => (building.Id, building.NameCorpus)).ToList(),
                    id => _api.DeleteAsync("buildings", id, cascade: true),
                    LoadAsync));
            return;
        }

        var building = targets[0];
        await RequestDeleteAsync(
            "Корпус",
            building.NameCorpus,
            () => _api.GetDependenciesAsync("buildings", building.Id),
            async () =>
            {
                var result = await _api.DeleteAsync("buildings", building.Id, cascade: true);
                if (result.Success)
                    await LoadAsync();
                return result.Success;
            });
    }

    // --- Кабинеты ---

    [RelayCommand]
    private void AddCabinet()
    {
        ErrorMessage = null;
        EditingCabinetId = null;
        CabinetNumber = string.Empty;
        CabinetBuilding = Buildings.FirstOrDefault();
        CabinetType = CabinetTypes.FirstOrDefault();
        IsCabinetEditorOpen = true;
    }

    [RelayCommand]
    private void EditCabinet()
    {
        if (SelectedCabinet is null)
            return;

        ErrorMessage = null;
        EditingCabinetId = SelectedCabinet.Id;
        CabinetNumber = SelectedCabinet.NumCab;
        CabinetBuilding = Buildings.FirstOrDefault(b => b.Id == SelectedCabinet.CorpusId);
        CabinetType = CabinetTypes.FirstOrDefault(t => t.Id == SelectedCabinet.TypeCabinetId);
        IsCabinetEditorOpen = true;
    }

    [RelayCommand]
    private void CancelCabinet() => IsCabinetEditorOpen = false;

    [RelayCommand]
    private async Task SaveCabinetAsync()
    {
        if (string.IsNullOrWhiteSpace(CabinetNumber))
        {
            ErrorMessage = "Номер кабинета обязателен";
            return;
        }

        var request = new CabinetRequest
        {
            NumCab = CabinetNumber.Trim(),
            CorpusId = CabinetBuilding?.Id,
            TypeCabinetId = CabinetType?.Id
        };

        var result = EditingCabinetId.HasValue
            ? await _api.UpdateCabinetAsync(EditingCabinetId.Value, request)
            : await _api.CreateCabinetAdminAsync(request);

        if (!result.Success)
        {
            ErrorMessage = result.Error;
            return;
        }

        IsCabinetEditorOpen = false;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task DeleteCabinetAsync()
    {
        var targets = SelectedCabinets.Count > 0
            ? SelectedCabinets.ToList()
            : SelectedCabinet is null
                ? new List<CabinetDto>()
                : new List<CabinetDto> { SelectedCabinet };

        if (targets.Count == 0)
            return;

        if (targets.Count > 1)
        {
            await RequestDeleteManyAsync(
                "Кабинеты",
                targets.Select(cabinet => $"№ {cabinet.NumCab}").ToList(),
                () => DeleteManyAsync(
                    targets.Select(cabinet => (cabinet.Id, $"№ {cabinet.NumCab}")).ToList(),
                    id => _api.DeleteAsync("cabinets", id, cascade: true),
                    LoadAsync));
            return;
        }

        var cabinet = targets[0];
        await RequestDeleteAsync(
            "Кабинет",
            $"№ {cabinet.NumCab}",
            () => _api.GetDependenciesAsync("cabinets", cabinet.Id),
            async () =>
            {
                var result = await _api.DeleteAsync("cabinets", cabinet.Id, cascade: true);
                if (result.Success)
                    await LoadAsync();
                return result.Success;
            });
    }

    // --- Звонки ---

    [RelayCommand]
    private void AddLesson()
    {
        ErrorMessage = null;
        EditingLessonId = null;
        LessonNumber = string.Empty;
        SetLessonTime("09:00", "09:45");
        LessonBuilding = Buildings.FirstOrDefault();
        IsLessonEditorOpen = true;
    }

    [RelayCommand]
    private void EditLesson()
    {
        if (SelectedLesson is null)
            return;

        ErrorMessage = null;
        EditingLessonId = SelectedLesson.Id;
        LessonNumber = SelectedLesson.NumberLesson;
        SetLessonTime(SelectedLesson.TimeStart, SelectedLesson.TimeEnd);
        LessonBuilding = Buildings.FirstOrDefault(b => b.Id == SelectedLesson.CorpusId);
        IsLessonEditorOpen = true;
    }

    [RelayCommand]
    private void CancelLesson() => IsLessonEditorOpen = false;

    [RelayCommand]
    private async Task SaveLessonAsync()
    {
        if (LessonBuilding is null)
        {
            ErrorMessage = "Выберите корпус";
            return;
        }
        if (string.IsNullOrWhiteSpace(LessonNumber))
        {
            ErrorMessage = "Номер урока обязателен";
            return;
        }
        if (string.IsNullOrWhiteSpace(LessonStart))
        {
            ErrorMessage = "Укажите время начала урока";
            return;
        }
        if (!TimeInputFormatter.TryParse(LessonStart, out var start))
        {
            ErrorMessage = "Начало урока должно быть в формате ЧЧ:ММ";
            return;
        }
        if (string.IsNullOrWhiteSpace(LessonEnd))
        {
            ErrorMessage = "Укажите время окончания урока";
            return;
        }
        if (!TimeInputFormatter.TryParse(LessonEnd, out var end))
        {
            ErrorMessage = "Окончание урока должно быть в формате ЧЧ:ММ";
            return;
        }
        if (end <= start)
        {
            ErrorMessage = "Окончание урока должно быть позже начала";
            return;
        }

        var request = new LessonTimeRequest
        {
            CorpusId = LessonBuilding.Id,
            NumberLesson = LessonNumber.Trim(),
            TimeStart = TimeInputFormatter.ToText(start),
            TimeEnd = TimeInputFormatter.ToText(end)
        };

        var result = EditingLessonId.HasValue
            ? await _api.UpdateLessonTimeAsync(EditingLessonId.Value, request)
            : await _api.CreateLessonTimeAsync(request);

        if (!result.Success)
        {
            ErrorMessage = result.Error;
            return;
        }

        IsLessonEditorOpen = false;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task DeleteLessonAsync()
    {
        var targets = SelectedLessons.Count > 0
            ? SelectedLessons.ToList()
            : SelectedLesson is null
                ? new List<LessonTimeDto>()
                : new List<LessonTimeDto> { SelectedLesson };

        if (targets.Count == 0)
            return;

        if (targets.Count > 1)
        {
            await RequestDeleteManyAsync(
                "Звонки",
                targets.Select(lesson => $"Урок {lesson.NumberLesson}").ToList(),
                () => DeleteManyAsync(
                    targets.Select(lesson => (lesson.Id, $"Урок {lesson.NumberLesson}")).ToList(),
                    id => _api.DeleteAsync("lessontimes", id, cascade: true),
                    LoadAsync));
            return;
        }

        var lesson = targets[0];
        await RequestDeleteAsync(
            "Звонок",
            $"Урок {lesson.NumberLesson} ({lesson.TimeStart}–{lesson.TimeEnd})",
            () => _api.GetDependenciesAsync("lessontimes", lesson.Id),
            async () =>
            {
                var result = await _api.DeleteAsync("lessontimes", lesson.Id, cascade: true);
                if (result.Success)
                    await LoadAsync();
                return result.Success;
            });
    }
}
