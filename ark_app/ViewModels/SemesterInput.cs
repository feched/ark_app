using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ark_app.ViewModels;

/// <summary>Поле ввода часов для одного семестра в редакторе строки плана.</summary>
public sealed class SemesterInput : ObservableObject
{
    private string _hours = "0";

    public int SemesterNumber { get; init; }
    public string Header => $"{SemesterNumber} сем.";

    /// <summary>Часы семестра. Допускаются только цифры.</summary>
    public string Hours
    {
        get => _hours;
        set
        {
            var digits = new string((value ?? string.Empty).Where(char.IsDigit).ToArray());
            SetProperty(ref _hours, digits);
        }
    }
}
