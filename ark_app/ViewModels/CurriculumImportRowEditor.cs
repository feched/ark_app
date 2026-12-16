using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ark_app.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ark_app.ViewModels;

/// <summary>
/// Редактируемая строка предпросмотра импорта учебного плана.
///
/// Позволяет исправить индекс, наименование, часы по семестрам и итоговые
/// колонки нагрузки, а также исключить строку из импорта (например, раздел
/// «Общие дисциплины» или итоговую строку), не теряя остальные данные файла.
/// </summary>
public sealed class CurriculumImportRowEditor : ObservableObject
{
    private const int SemesterCount = 8;

    private readonly string[] _semesterHours = new string[SemesterCount];
    private readonly bool[] _isExam = new bool[SemesterCount];
    private readonly bool[] _isTest = new bool[SemesterCount];
    private readonly bool[] _isDiffTest = new bool[SemesterCount];

    private string _index = string.Empty;
    private string _name = string.Empty;
    private bool _include;
    private string _totalLoad = string.Empty;
    private string _independentWork = string.Empty;
    private string _consultations = string.Empty;
    private string _attestation = string.Empty;

    public CurriculumImportRowEditor(CurriculumImportRowDto source)
    {
        RowNumber = source.RowNumber;
        WasRecognized = source.IsRecognized;
        SourceMessage = source.Message;
        _index = source.Index ?? string.Empty;
        _name = source.Name ?? string.Empty;
        _include = source.IsRecognized;

        TotalClasses = source.TotalClasses;
        Theory = source.Theory;
        Labs = source.Labs;
        Coursework = source.Coursework;
        Practice = source.Practice;

        _totalLoad = source.TotalLoad.ToString(CultureInfo.InvariantCulture);
        _independentWork = source.IndependentWork.ToString(CultureInfo.InvariantCulture);
        _consultations = source.Consultations.ToString(CultureInfo.InvariantCulture);
        _attestation = source.Attestation.ToString(CultureInfo.InvariantCulture);

        for (var semester = 1; semester <= SemesterCount; semester++)
        {
            var load = source.SemesterHours
                .FirstOrDefault(item => item.SemesterNumber == semester);

            _semesterHours[semester - 1] = (load?.Hours ?? 0).ToString(CultureInfo.InvariantCulture);
            _isExam[semester - 1] = load?.IsExam ?? false;
            _isTest[semester - 1] = load?.IsTest ?? false;
            _isDiffTest[semester - 1] = load?.IsDiffTest ?? false;
        }
    }

    /// <summary>Номер строки в исходном файле Excel.</summary>
    public int RowNumber { get; }

    /// <summary>Была ли строка распознана парсером автоматически.</summary>
    public bool WasRecognized { get; }

    /// <summary>Сообщение парсера о причине, по которой строка не распознана.</summary>
    public string? SourceMessage { get; }

    /// <summary>Индекс дисциплины, например «09.02.11» или «ОГСЭ.01».</summary>
    public string Index
    {
        get => _index;
        set
        {
            if (SetProperty(ref _index, value ?? string.Empty))
                NotifyDerivedState();
        }
    }

    /// <summary>Наименование дисциплины.</summary>
    public string Name
    {
        get => _name;
        set
        {
            if (SetProperty(ref _name, value ?? string.Empty))
                NotifyDerivedState();
        }
    }

    /// <summary>Сохранять ли строку при импорте.</summary>
    public bool Include
    {
        get => _include;
        set
        {
            if (SetProperty(ref _include, value))
                NotifyDerivedState();
        }
    }

    public string Semester1
    {
        get => _semesterHours[0];
        set => SetSemesterHours(0, value);
    }

    public string Semester2
    {
        get => _semesterHours[1];
        set => SetSemesterHours(1, value);
    }

    public string Semester3
    {
        get => _semesterHours[2];
        set => SetSemesterHours(2, value);
    }

    public string Semester4
    {
        get => _semesterHours[3];
        set => SetSemesterHours(3, value);
    }

    public string Semester5
    {
        get => _semesterHours[4];
        set => SetSemesterHours(4, value);
    }

    public string Semester6
    {
        get => _semesterHours[5];
        set => SetSemesterHours(5, value);
    }

    public string Semester7
    {
        get => _semesterHours[6];
        set => SetSemesterHours(6, value);
    }

    public string Semester8
    {
        get => _semesterHours[7];
        set => SetSemesterHours(7, value);
    }

    /// <summary>Общая нагрузка (колонка F).</summary>
    public string TotalLoad
    {
        get => _totalLoad;
        set => SetNumeric(ref _totalLoad, value, nameof(TotalLoad));
    }

    /// <summary>Самостоятельная учебная работа (колонка G).</summary>
    public string IndependentWork
    {
        get => _independentWork;
        set => SetNumeric(ref _independentWork, value, nameof(IndependentWork));
    }

    /// <summary>Консультации (колонка M).</summary>
    public string Consultations
    {
        get => _consultations;
        set => SetNumeric(ref _consultations, value, nameof(Consultations));
    }

    /// <summary>Промежуточная аттестация (колонка N).</summary>
    public string Attestation
    {
        get => _attestation;
        set => SetNumeric(ref _attestation, value, nameof(Attestation));
    }

    public int TotalClasses { get; }
    public int Theory { get; }
    public int Labs { get; }
    public int Coursework { get; }
    public int Practice { get; }

    public bool HasName => !string.IsNullOrWhiteSpace(Name);

    public int SemesterTotal => _semesterHours.Sum(ParseHours);

    public int TotalLoadValue => ParseHours(TotalLoad);

    public int IndependentWorkValue => ParseHours(IndependentWork);

    public int ConsultationsValue => ParseHours(Consultations);

    public int AttestationValue => ParseHours(Attestation);

    public int ComputedTotal =>
        SemesterTotal + IndependentWorkValue + ConsultationsValue + AttestationValue;

    /// <summary>Итог строки: общая нагрузка из Excel либо расчётная сумма.</summary>
    public int TotalHours => TotalLoadValue > 0 ? TotalLoadValue : ComputedTotal;

    public bool HasHours => SemesterTotal > 0;

    /// <summary>Сумма семестров и видов нагрузки не совпадает с итогом Excel.</summary>
    public bool HasConvergenceWarning => TotalLoadValue > 0 && ComputedTotal != TotalLoadValue;

    /// <summary>Включённая строка готова к сохранению.</summary>
    public bool IsValid => !Include || (HasName && HasHours);

    /// <summary>Подсказка в колонке «Проверка».</summary>
    public string Detail
    {
        get
        {
            if (!Include)
            {
                // Не распознанную строку показываем красной с причиной,
                // а вручную исключённую — серой.
                return !string.IsNullOrWhiteSpace(SourceMessage)
                    ? SourceMessage!
                    : "Исключена";
            }

            if (!HasName)
                return "Укажите наименование";

            if (!HasHours)
                return "Укажите часы";

            if (HasConvergenceWarning)
                return $"Сумма {ComputedTotal} ч. не совпадает с итогом {TotalLoadValue} ч.";

            return WasRecognized ? "Готово" : "Исправлена вручную";
        }
    }

    public List<SemesterLoadRequest> ToSemesterLoads() =>
        Enumerable.Range(1, SemesterCount)
            .Select(semester => new SemesterLoadRequest
            {
                SemesterNumber = semester,
                Hours = ParseHours(_semesterHours[semester - 1]),
                IsExam = _isExam[semester - 1],
                IsTest = _isTest[semester - 1],
                IsDiffTest = _isDiffTest[semester - 1]
            })
            .Where(load => load.Hours > 0 || load.IsExam || load.IsTest || load.IsDiffTest)
            .ToList();

    public CurriculumImportConfirmItem ToConfirmItem() => new()
    {
        RowNumber = RowNumber,
        Code = Index,
        Name = Name.Trim(),
        SemesterLoads = ToSemesterLoads(),
        TotalLoad = TotalLoadValue,
        IndependentWork = IndependentWorkValue,
        TotalClasses = TotalClasses,
        Theory = Theory,
        Labs = Labs,
        Coursework = Coursework,
        Practice = Practice,
        Consultations = ConsultationsValue,
        Attestation = AttestationValue
    };

    private void SetSemesterHours(int index, string? value)
    {
        var digits = new string((value ?? string.Empty).Where(char.IsDigit).ToArray());
        if (_semesterHours[index] == digits)
            return;

        _semesterHours[index] = digits;
        OnPropertyChanged($"Semester{index + 1}");
        NotifyDerivedState();
    }

    private void SetNumeric(ref string field, string? value, string propertyName)
    {
        var digits = new string((value ?? string.Empty).Where(char.IsDigit).ToArray());
        if (field == digits)
            return;

        field = digits;
        OnPropertyChanged(propertyName);
        NotifyDerivedState();
    }

    private void NotifyDerivedState()
    {
        OnPropertyChanged(nameof(HasName));
        OnPropertyChanged(nameof(HasHours));
        OnPropertyChanged(nameof(SemesterTotal));
        OnPropertyChanged(nameof(TotalLoadValue));
        OnPropertyChanged(nameof(IndependentWorkValue));
        OnPropertyChanged(nameof(ConsultationsValue));
        OnPropertyChanged(nameof(AttestationValue));
        OnPropertyChanged(nameof(ComputedTotal));
        OnPropertyChanged(nameof(TotalHours));
        OnPropertyChanged(nameof(HasConvergenceWarning));
        OnPropertyChanged(nameof(IsValid));
        OnPropertyChanged(nameof(Detail));
    }

    private static int ParseHours(string? value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var hours)
            ? hours
            : 0;
}
