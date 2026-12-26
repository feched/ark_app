namespace ark_app.Models;

/// <summary>
/// Результат запроса PDF расписания на день. При успехе содержит байты
/// файла, при ошибке — понятное пользователю сообщение.
/// </summary>
public sealed class SchedulePdfResult
{
    public bool Success { get; init; }
    public byte[]? Content { get; init; }
    public string? Error { get; init; }

    public static SchedulePdfResult Ok(byte[] content) => new()
    {
        Success = true,
        Content = content
    };

    public static SchedulePdfResult Fail(string error) => new()
    {
        Success = false,
        Error = error
    };
}
