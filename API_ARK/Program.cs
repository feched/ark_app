using API_ARK;

// Точка входа автономного API (dotnet run / тесты WebApplicationFactory).
// Сборка хоста вынесена в ArkApiHost, чтобы тот же API можно было поднять
// внутри единого exe-лаунчера EduCore.
var app = ArkApiHost.Build(args);
app.Run();

/// <summary>Точка входа доступна интеграционным тестам через WebApplicationFactory.</summary>
public partial class Program { }
