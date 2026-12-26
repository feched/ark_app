namespace ark_app.Models;

/// <summary>
/// Сохранённая учётная запись для автозаполнения формы входа.
/// Это не сессия: refresh-токен по-прежнему живёт отдельно в session.json,
/// а учётные данные лишь дополняют повторный вход после выхода или истечения токена.
/// </summary>
public class SavedCredential
{
    public string Login { get; set; } = string.Empty;

    /// <summary>
    /// Пароль в открытом виде существует только в памяти после расшифровки.
    /// На диск сохраняется защищённое значение (см. CredentialsStore).
    /// </summary>
    public string Password { get; set; } = string.Empty;

    /// <summary>Момент последнего успешного входа (UTC).</summary>
    public DateTime LastUsedAt { get; set; }

    /// <summary>Подпись для выпадающего списка на форме входа.</summary>
    public string LastUsedLabel =>
        LastUsedAt == default
            ? string.Empty
            : $"последний вход {LastUsedAt.ToLocalTime():dd.MM.yyyy в HH:mm}";
}
