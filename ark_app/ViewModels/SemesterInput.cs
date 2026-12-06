namespace ark_app.ViewModels;

/// <summary>Поле ввода часов для одного семестра в редакторе строки плана.</summary>
public sealed class SemesterInput
{
    public int SemesterNumber { get; init; }
    public string Header => $"{SemesterNumber} сем.";
    public string Hours { get; set; } = "0";
}
