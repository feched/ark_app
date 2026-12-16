namespace ark_app.ViewModels;

/// <summary>
/// Ограничивает ввод номера кабинета. Разрешены буквы, цифры, пробелы и
/// разделители, используемые в нумерации аудиторий: «2-4», «204а», «12/3».
/// </summary>
public static class CabinetNumberInput
{
    private static bool IsAllowed(char value) =>
        char.IsLetterOrDigit(value) ||
        char.IsWhiteSpace(value) ||
        value is '-' or '/' or '.' or '№';

    public static string Sanitize(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        var normalized = value
            .Replace('–', '-')
            .Replace('—', '-')
            .Replace('−', '-');

        return new string(normalized.Where(IsAllowed).ToArray());
    }
}
