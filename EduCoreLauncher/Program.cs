using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using API_ARK;
using API_ARK.Services;
using Avalonia;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace EduCoreLauncher;

/// <summary>
/// Единая точка входа EduCore: при двойном клике по EduCore.exe
/// 1) проверяет/создаёт базу данных PostgreSQL, применяет миграции и добавляет
///    пользователей (администратор, методист, преподаватель);
/// 2) поднимает ASP.NET Core API внутри этого же процесса на свободном
///    локальном порту;
/// 3) открывает desktop-клиент Avalonia, который обращается к этому API.
/// </summary>
internal static class Program
{
    private const string DefaultConnectionString =
        "Host=localhost;Port=5432;Database=edu_core_db;Username=edu_core_user;Password=EduCore2026!";

    private const string DefaultJwtKey =
        "EduCore-2026-Local-Jwt-Signing-Key-ChangeMe-9f4c2b7a1e6d8c3f";

    private const string ConfigFileName = "edu_core.config.json";

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

    [STAThread]
    public static int Main(string[] args)
    {
        var logPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EduCore", "logs", "launcher.log");
        Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);

        WebApplication? apiApp = null;
        try
        {
            Log(logPath, "Запуск EduCore.");

            var settings = LoadSettings(logPath);

            Log(logPath, "Проверка базы данных и применение миграций...");
            DatabaseBootstrapper
                .EnsureCreatedAndSeededAsync(settings.ConnectionString, message => Log(logPath, message))
                .GetAwaiter()
                .GetResult();
            Log(logPath, "База данных готова.");

            apiApp = ArkApiHost.Build(args, builder =>
            {
                builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = settings.ConnectionString,
                    ["Jwt:Key"] = settings.JwtKey,
                    ["Jwt:Issuer"] = "ARK_API",
                    ["Jwt:Audience"] = "ARK_Client",
                    ["Jwt:AccessTokenMinutes"] = "15",
                    ["Auth:RememberMeDays"] = "30",
                    ["Auth:SessionHours"] = "8"
                });

                builder.WebHost.UseUrls("http://127.0.0.1:0");
                builder.Logging.SetMinimumLevel(LogLevel.Warning);
            });

            apiApp.StartAsync().GetAwaiter().GetResult();

            var baseUrl = ResolveApiUrl(apiApp);
            Environment.SetEnvironmentVariable("EDUCORE_API_URL", baseUrl);
            Log(logPath, $"API запущен: {baseUrl}");

            ark_app.Program.BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

            Log(logPath, "Клиент закрыт, остановка API.");
            return 0;
        }
        catch (Exception ex)
        {
            Log(logPath, "Ошибка запуска: " + ex);
            ShowStartupError(ex, logPath);
            return 1;
        }
        finally
        {
            if (apiApp is not null)
            {
                try
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    apiApp.StopAsync(cts.Token).GetAwaiter().GetResult();
                    ((IAsyncDisposable)apiApp).DisposeAsync().AsTask().GetAwaiter().GetResult();
                }
                catch
                {
                    // Приложение уже завершается — подавляем вторичные ошибки остановки.
                }
            }
        }
    }

    private static string ResolveApiUrl(WebApplication app)
    {
        var addresses = app.Services
            .GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>()
            .Features.Get<IServerAddressesFeature>()?.Addresses;

        var address = addresses?.FirstOrDefault() ?? app.Urls.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(address))
            throw new InvalidOperationException("Не удалось определить адрес локального API.");

        return address.TrimEnd('/') + "/";
    }

    private static (string ConnectionString, string JwtKey) LoadSettings(string logPath)
    {
        var connectionString = DefaultConnectionString;
        var jwtKey = DefaultJwtKey;

        // Необязательный файл рядом с exe: edu_core.config.json
        // { "ConnectionStrings": { "DefaultConnection": "..." }, "Jwt": { "Key": "..." } }
        var configPath = Path.Combine(AppContext.BaseDirectory, ConfigFileName);
        if (File.Exists(configPath))
        {
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(configPath, Encoding.UTF8));
                var root = document.RootElement;

                if (root.TryGetProperty("ConnectionStrings", out var cs) &&
                    cs.TryGetProperty("DefaultConnection", out var csValue) &&
                    !string.IsNullOrWhiteSpace(csValue.GetString()))
                    connectionString = csValue.GetString()!;

                if (root.TryGetProperty("Jwt", out var jwt) &&
                    jwt.TryGetProperty("Key", out var keyValue) &&
                    !string.IsNullOrWhiteSpace(keyValue.GetString()))
                    jwtKey = keyValue.GetString()!;

                Log(logPath, $"Загружены настройки из {ConfigFileName}.");
            }
            catch (Exception ex)
            {
                Log(logPath, $"Не удалось прочитать {ConfigFileName}: {ex.Message}. Используются настройки по умолчанию.");
            }
        }

        // Переменные окружения имеют наивысший приоритет.
        connectionString =
            Environment.GetEnvironmentVariable("EDUCORE_CONNECTION") ??
            Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection") ??
            connectionString;

        jwtKey =
            Environment.GetEnvironmentVariable("EDUCORE_JWT_KEY") ??
            Environment.GetEnvironmentVariable("Jwt__Key") ??
            jwtKey;

        if (string.IsNullOrWhiteSpace(jwtKey) || Encoding.UTF8.GetByteCount(jwtKey) < 32)
            throw new InvalidOperationException("Jwt:Key должен быть не короче 32 байт.");

        return (connectionString, jwtKey);
    }

    private static void Log(string logPath, string message)
    {
        try
        {
            File.AppendAllText(
                logPath,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}",
                Encoding.UTF8);
        }
        catch
        {
            // Логирование не должно мешать запуску приложения.
        }
    }

    private static void ShowStartupError(Exception ex, string logPath)
    {
        var text =
            "Не удалось запустить EduCore." + Environment.NewLine + Environment.NewLine +
            ex.Message + Environment.NewLine + Environment.NewLine +
            "Проверьте, что служба PostgreSQL запущена и логин/пароль в строке подключения верны." + Environment.NewLine +
            $"Подробности записаны в файл:{Environment.NewLine}{logPath}";

        MessageBoxW(IntPtr.Zero, text, "EduCore — ошибка запуска", 0x00000010);
    }
}
