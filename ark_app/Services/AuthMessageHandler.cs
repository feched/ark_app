using System.Net;
using System.Net.Http.Headers;

namespace ark_app.Services;

/// <summary>
/// Подставляет access-токен в каждый запрос и при 401 один раз обновляет
/// пару токенов через /api/auth/refresh, после чего повторяет запрос.
/// </summary>
internal sealed class AuthMessageHandler : DelegatingHandler
{
    private readonly Func<string?> _accessToken;
    private readonly Func<Task<bool>> _refreshAsync;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);

    public AuthMessageHandler(Func<string?> accessToken, Func<Task<bool>> refreshAsync)
    {
        _accessToken = accessToken;
        _refreshAsync = refreshAsync;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var tokenUsedForRequest = _accessToken();
        ApplyBearer(request, tokenUsedForRequest);

        // Тело запроса нужно сохранить, чтобы иметь возможность отправить его повторно.
        var snapshot = await RequestSnapshot.CaptureAsync(request, cancellationToken);

        var response = await base.SendAsync(request, cancellationToken);
        if (response.StatusCode != HttpStatusCode.Unauthorized)
            return response;

        await _refreshGate.WaitAsync(cancellationToken);
        try
        {
            // Пока ждали блокировку, другой запрос мог уже обновить токен.
            if (_accessToken() == tokenUsedForRequest)
            {
                if (!await _refreshAsync())
                    return response;
            }

            response.Dispose();

            using var retry = snapshot.CreateRequest();
            ApplyBearer(retry, _accessToken());
            return await base.SendAsync(retry, cancellationToken);
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    private static void ApplyBearer(HttpRequestMessage request, string? token)
    {
        if (!string.IsNullOrWhiteSpace(token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private sealed class RequestSnapshot
    {
        private HttpMethod _method = HttpMethod.Get;
        private Uri? _uri;
        private Version _version = HttpVersion.Version11;
        private Dictionary<string, string[]> _headers = new();
        private Dictionary<string, string[]>? _contentHeaders;
        private byte[]? _body;

        public static async Task<RequestSnapshot> CaptureAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            return new RequestSnapshot
            {
                _method = request.Method,
                _uri = request.RequestUri,
                _version = request.Version,
                _headers = request.Headers.ToDictionary(h => h.Key, h => h.Value.ToArray()),
                _body = request.Content is null
                    ? null
                    : await request.Content.ReadAsByteArrayAsync(cancellationToken),
                _contentHeaders = request.Content?.Headers
                    .ToDictionary(h => h.Key, h => h.Value.ToArray())
            };
        }

        public HttpRequestMessage CreateRequest()
        {
            var retry = new HttpRequestMessage(_method, _uri) { Version = _version };

            foreach (var header in _headers)
                retry.Headers.TryAddWithoutValidation(header.Key, header.Value);

            if (_body is not null)
            {
                var content = new ByteArrayContent(_body);
                if (_contentHeaders is not null)
                {
                    foreach (var header in _contentHeaders)
                        content.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }

                retry.Content = content;
            }

            return retry;
        }
    }
}
