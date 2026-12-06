using System.Text.Json;
using ark_app.Models;

namespace ark_app.Services;

/// <summary>
/// Хранение refresh-сессии на диске. Файл лежит в профиле пользователя
/// (%LOCALAPPDATA%\EduCore\session.json), а не рядом с exe.
/// </summary>
public sealed class TokenStorage
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public string FilePath { get; }

    public TokenStorage(string? filePath = null)
    {
        FilePath = filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EduCore",
            "session.json");
    }

    public StoredSession? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            var json = File.ReadAllText(FilePath);
            return JsonSerializer.Deserialize<StoredSession>(json, JsonOptions);
        }
        catch
        {
            // Повреждённый файл не должен мешать запуску приложения.
            return null;
        }
    }

    public void Save(StoredSession session)
    {
        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        File.WriteAllText(FilePath, JsonSerializer.Serialize(session, JsonOptions));
    }

    public void Clear()
    {
        try
        {
            if (File.Exists(FilePath))
                File.Delete(FilePath);
        }
        catch
        {
            // Файл может быть занят антивирусом — сессия всё равно очищена в памяти.
        }
    }
}
