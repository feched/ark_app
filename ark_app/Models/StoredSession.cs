namespace ark_app.Models;

/// <summary>
/// Сохраняемая на диск часть сессии. Access-токен намеренно не сохраняется:
/// после запуска приложения он получается заново через refresh-токен.
/// </summary>
public class StoredSession
{
    public string RefreshToken { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string Login { get; set; } = string.Empty;
    public DateTime RefreshTokenExpiresAt { get; set; }
}
