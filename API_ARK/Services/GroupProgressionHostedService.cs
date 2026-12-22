using ARK_Infrastructure.Data;
using ARK_Infrastructure.Services;

namespace API_ARK.Services;

/// <summary>
/// При старте API переводит учебные группы на актуальный курс (M17).
/// В тестовом окружении не запускается, чтобы не менять подготовленные
/// тестовые данные.
/// </summary>
public sealed class GroupProgressionHostedService : IHostedService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<GroupProgressionHostedService> _logger;

    public GroupProgressionHostedService(
        IServiceScopeFactory scopeFactory,
        IHostEnvironment environment,
        ILogger<GroupProgressionHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _environment = environment;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (_environment.IsEnvironment("Testing"))
            return;

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var moved = await GroupProgressionService.AdvanceAsync(
                db, cancellationToken: cancellationToken);
            if (moved > 0)
                _logger.LogInformation("Группы переведены на следующий курс: {Count}", moved);
        }
        catch (Exception ex)
        {
            // Проблемы с переводом групп не должны мешать запуску приложения.
            _logger.LogWarning(ex, "Не удалось автоматически перевести группы на следующий курс");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
