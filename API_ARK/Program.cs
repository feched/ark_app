using API_ARK;

// Точка входа автономного API (dotnet run / тесты WebApplicationFactory).
// Сборка хоста вынесена в ArkApiHost, чтобы тот же API можно было поднять
// внутри единого exe-лаунчера EduCore.
WebApplication app;
try
{
    app = ArkApiHost.Build(args);
}
catch (InvalidOperationException ex) when (ex.Message.Contains("переменной окружения", StringComparison.Ordinal))
{
    // Понятное сообщение о незаданных секретах вместо трассировки стека.
    Console.Error.WriteLine("Ошибка конфигурации API: " + ex.Message);
    return 1;
}

app.Run();
return 0;

/// <summary>Точка входа доступна интеграционным тестам через WebApplicationFactory.</summary>
public partial class Program { }
