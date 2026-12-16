using System.Net.Http;

namespace ark_app.Services;

/// <summary>
/// Клиент и API запускаются одновременно, поэтому первый GET-запрос может
/// прийти раньше, чем сервер начнёт принимать соединения. Такие запросы
/// повторяем несколько секунд, чтобы стартовые экраны не оставались пустыми.
/// </summary>
internal sealed class StartupResilienceHandler : DelegatingHandler
{
    private static readonly TimeSpan[] RetryDelays =
    {
        TimeSpan.FromMilliseconds(200),
        TimeSpan.FromMilliseconds(400),
        TimeSpan.FromMilliseconds(800),
        TimeSpan.FromMilliseconds(1200),
        TimeSpan.FromMilliseconds(2000)
    };

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        // Повторяем только GET: у них нет тела, а значит запрос можно безопасно
        // отправить ещё раз, не опасаясь двойного создания данных.
        if (request.Method != HttpMethod.Get)
            return await base.SendAsync(request, cancellationToken);

        var current = request;

        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await base.SendAsync(current, cancellationToken);
            }
            catch (HttpRequestException) when (
                attempt < RetryDelays.Length &&
                !cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(RetryDelays[attempt], cancellationToken);
                current = Clone(current);
            }
        }
    }

    private static HttpRequestMessage Clone(HttpRequestMessage request)
    {
        var clone = new HttpRequestMessage(request.Method, request.RequestUri)
        {
            Version = request.Version,
            VersionPolicy = request.VersionPolicy
        };

        foreach (var header in request.Headers)
            clone.Headers.TryAddWithoutValidation(header.Key, header.Value);

        foreach (var option in request.Options)
            clone.Options.Set(new HttpRequestOptionsKey<object?>(option.Key), option.Value);

        return clone;
    }
}
