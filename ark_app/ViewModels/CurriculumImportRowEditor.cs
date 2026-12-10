using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ark_app.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ark_app.ViewModels;

/// <summary>
/// Редактируемая строка предпросмотра импорта учебного плана.
///
/// Позволяет исправить индекс, наименование и часы по семестрам, а также
/// исключить строку из импорта (например, раздел «Общие дисциплины» или
/// итоговую строку), не теряя остальные данные файла.
/// </summary>
public sealed class CurriculumImportRowEditor : ObservableObject
{
    private const int SemesterCount = 8;

    private readonly string[] _semesterHours = new string[SemesterCount];

    private string _index = string.Empty;
    private string _name = string.Empty;
    private bool _include;

    public CurriculumImportRowEditor(CurriculumImportRowDto source)
    {
        RowNumber = source.RowNumber;
        WasRecognized = source.IsRecognized;
        SourceMessage = source.Message;
        _index = source.Index ?? string.Empty;
        _name = source.Name ?? string.Empty;
        _include = source.IsRecognized;

        for (var semester = 1; semester <= SemesterCount; semester++)
        {
            var hours = source.SemesterHours
                .FirstOrDefault(load => load.SemesterNumber == semester)?.Hours ?? 0;
            _semesterHours[semester - 1] = hours.ToString(CultureInfo.InvariantCulture);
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

    public bool HasName => !string.IsNullOrWhiteSpace(Name);

    public bool HasHours => TotalHours > 0;

    public int TotalHours => _semesterHours.Sum(ParseHours);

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

            return WasRecognized ? "Готово" : "Исправлена вручную";
        }
    }

    public List<SemesterLoadRequest> ToSemesterLoads() =>
        Enumerable.Range(1, SemesterCount)
            .Select(semester => new SemesterLoadRequest
            {
                SemesterNumber = semester,
                Hours = ParseHours(_semesterHours[semester - 1])
            })
            .Where(load => load.Hours > 0)
            .ToList();

    private void SetSemesterHours(int index, string? value)
    {
        var digits = new string((value ?? string.Empty).Where(char.IsDigit).ToArray());
        if (_semesterHours[index] == digits)
            return;

        _semesterHours[index] = digits;
        OnPropertyChanged($"Semester{index + 1}");
        NotifyDerivedState();
    }

    private void NotifyDerivedState()
    {
        OnPropertyChanged(nameof(HasName));
        OnPropertyChanged(nameof(HasHours));
        OnPropertyChanged(nameof(TotalHours));
        OnPropertyChanged(nameof(IsValid));
        OnPropertyChanged(nameof(Detail));
    }

    private static int ParseHours(string? value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var hours)
            ? hours
            : 0;
}
