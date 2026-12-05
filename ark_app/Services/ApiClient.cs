using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using ark_app.Models;

namespace ark_app.Services;

public sealed class ApiClient : IApiClient, IDisposable
{
    private const string DefaultBaseUrl = "https://localhost:7015/";

    private readonly HttpClient _http;
    private readonly HttpClient _authHttp;
    private readonly TokenStorage _storage;

    private string? _accessToken;
    private string? _refreshToken;
    private DateTime _accessTokenExpiresAt;
    private bool _rememberMe;
    private string? _login;

    public string? CurrentUserRole { get; private set; }
    public bool IsAuthenticated => !string.IsNullOrEmpty(_accessToken) || !string.IsNullOrEmpty(_refreshToken);

    public ApiClient() : this(new TokenStorage())
    {
    }

    public ApiClient(TokenStorage storage, string baseUrl = DefaultBaseUrl, bool ignoreSslErrors = true)
    {
        _storage = storage;

        _authHttp = new HttpClient(CreateHandler(ignoreSslErrors))
        {
            BaseAddress = new Uri(baseUrl),
            Timeout = TimeSpan.FromSeconds(30)
        };

        var authHandler = new AuthMessageHandler(() => _accessToken, RefreshTokensAsync)
        {
            InnerHandler = CreateHandler(ignoreSslErrors)
        };

        _http = new HttpClient(authHandler)
        {
            BaseAddress = new Uri(baseUrl),
            Timeout = TimeSpan.FromSeconds(30)
        };
    }

    private static HttpClientHandler CreateHandler(bool ignoreSslErrors)
    {
        var handler = new HttpClientHandler();

        // Локальный API использует самоподписанный сертификат Visual Studio.
        // Для продуктивной сборки передайте ignoreSslErrors: false.
        if (ignoreSslErrors)
            handler.ServerCertificateCustomValidationCallback = (_, _, _, _) => true;

        return handler;
    }

    public async Task<bool> LoginAsync(string login, string password, bool rememberMe)
    {
        var request = new LoginRequest
        {
            Login = login,
            Password = password,
            RememberMe = rememberMe
        };

        var response = await _authHttp.PostAsJsonAsync("api/auth/login", request);
        if (!response.IsSuccessStatusCode)
            return false;

        var result = await response.Content.ReadFromJsonAsync<LoginResponse>();
        if (result is null ||
            string.IsNullOrWhiteSpace(result.AccessToken) ||
            string.IsNullOrWhiteSpace(result.RefreshToken))
            return false;

        ApplyTokens(result, rememberMe, login);
        return true;
    }

    public async Task<bool> TryRestoreSessionAsync()
    {
        var stored = _storage.Load();
        if (stored is null || string.IsNullOrWhiteSpace(stored.RefreshToken))
            return false;

        if (stored.RefreshTokenExpiresAt != default &&
            stored.RefreshTokenExpiresAt <= DateTime.UtcNow)
        {
            _storage.Clear();
            return false;
        }

        _refreshToken = stored.RefreshToken;
        _login = stored.Login;
        CurrentUserRole = stored.Role;
        _rememberMe = true;

        if (await RefreshTokensAsync())
            return true;

        ClearSession();
        return false;
    }

    public async Task LogoutAsync()
    {
        var refreshToken = _refreshToken;

        if (!string.IsNullOrWhiteSpace(refreshToken))
        {
            try
            {
                await _authHttp.PostAsJsonAsync("api/auth/logout", new LogoutRequest
                {
                    RefreshToken = refreshToken
                });
            }
            catch
            {
                // Даже если сервер недоступен, локальную сессию нужно очистить.
            }
        }

        ClearSession();
    }

    /// <summary>
    /// Обновляет пару токенов. Вызывается из AuthMessageHandler при 401.
    /// </summary>
    private async Task<bool> RefreshTokensAsync()
    {
        var refreshToken = _refreshToken;
        if (string.IsNullOrWhiteSpace(refreshToken))
            return false;

        try
        {
            var response = await _authHttp.PostAsJsonAsync("api/auth/refresh", new RefreshRequest
            {
                RefreshToken = refreshToken
            });

            if (!response.IsSuccessStatusCode)
            {
                // 400/401 означают, что сессия действительно недействительна.
                if (response.StatusCode is System.Net.HttpStatusCode.BadRequest
                    or System.Net.HttpStatusCode.Unauthorized)
                    ClearSession();

                return false;
            }

            var result = await response.Content.ReadFromJsonAsync<LoginResponse>();
            if (result is null ||
                string.IsNullOrWhiteSpace(result.AccessToken) ||
                string.IsNullOrWhiteSpace(result.RefreshToken))
            {
                ClearSession();
                return false;
            }

            ApplyTokens(result, _rememberMe, _login);
            return true;
        }
        catch (HttpRequestException)
        {
            // Сеть временно недоступна — сессию не уничтожаем.
            return false;
        }
        catch (TaskCanceledException)
        {
            return false;
        }
    }

    private void ApplyTokens(LoginResponse result, bool rememberMe, string? login)
    {
        _accessToken = result.AccessToken;
        _refreshToken = result.RefreshToken;
        _accessTokenExpiresAt = result.AccessTokenExpiresAt;
        CurrentUserRole = result.Role;
        _rememberMe = rememberMe;

        if (!string.IsNullOrWhiteSpace(login))
            _login = login;

        if (rememberMe && !string.IsNullOrWhiteSpace(_refreshToken))
        {
            _storage.Save(new StoredSession
            {
                RefreshToken = _refreshToken,
                Role = result.Role,
                Login = _login ?? string.Empty,
                RefreshTokenExpiresAt = result.RefreshTokenExpiresAt
            });
        }
        else
        {
            _storage.Clear();
        }
    }

    private void ClearSession()
    {
        _accessToken = null;
        _refreshToken = null;
        _accessTokenExpiresAt = default;
        CurrentUserRole = null;
        _rememberMe = false;
        _login = null;
        _storage.Clear();
    }

    // --- Справочники и группы ---

    public async Task<List<GroupDto>?> GetGroupsAsync(int? corpusId = null)
    {
        var url = corpusId.HasValue ? $"api/groups?corpusId={corpusId.Value}" : "api/groups";
        var response = await _http.GetAsync(url);
        if (!response.IsSuccessStatusCode)
            return null;

        return await response.Content.ReadFromJsonAsync<List<GroupDto>>(
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
    }

    public async Task<List<CorpusDto>?> GetCorpusesAsync() =>
        await _http.GetFromJsonAsync<List<CorpusDto>>("api/lookups/corpuses");

    public async Task<List<CourseDto>?> GetCoursesAsync() =>
        await _http.GetFromJsonAsync<List<CourseDto>>("api/lookups/courses");

    public async Task<List<SpecializationDto>?> GetSpecializationsAsync() =>
        await _http.GetFromJsonAsync<List<SpecializationDto>>("api/lookups/specializations");

    public async Task<GroupScheduleDto?> GetGroupScheduleAsync(int groupId, DateTime? date = null)
    {
        var suffix = date.HasValue
            ? $"?date={date.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}"
            : string.Empty;

        return await _http.GetFromJsonAsync<GroupScheduleDto>($"api/schedule/group/{groupId}{suffix}");
    }

    public async Task<CorpusScheduleDto?> GetCorpusScheduleAsync(int corpusId, DateTime date) =>
        await _http.GetFromJsonAsync<CorpusScheduleDto>(
            $"api/schedule/corpus/{corpusId}?date={date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");

    public async Task<List<ScheduleLessonDto>?> GetLessonsAsync(int corpusId) =>
        await _http.GetFromJsonAsync<List<ScheduleLessonDto>>($"api/lookups/lessons?corpusId={corpusId}");

    public async Task<List<TeacherDto>?> GetTeachersAsync() =>
        await _http.GetFromJsonAsync<List<TeacherDto>>("api/lookups/teachers");

    public async Task<List<CabinetDto>?> GetLookupCabinetsAsync(int? corpusId = null) =>
        await _http.GetFromJsonAsync<List<CabinetDto>>(
            corpusId.HasValue
                ? $"api/lookups/cabinets?corpusId={corpusId.Value}"
                : "api/lookups/cabinets");

    public async Task<ScheduleSaveResult> CreateScheduleEntryAsync(ScheduleEntryRequest request)
    {
        var response = await _http.PostAsJsonAsync("api/schedule", request);
        return await ReadSaveResultAsync(response);
    }

    public async Task<ScheduleSaveResult> UpdateScheduleEntryAsync(int id, ScheduleEntryRequest request)
    {
        var response = await _http.PutAsJsonAsync($"api/schedule/{id}", request);
        return await ReadSaveResultAsync(response);
    }

    private static async Task<ScheduleSaveResult> ReadSaveResultAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
            return ScheduleSaveResult.Ok();

        var json = await response.Content.ReadAsStringAsync();

        try
        {
            var conflict = JsonSerializer.Deserialize<ScheduleConflictResponse>(
                json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            if (conflict?.Conflicts is { Count: > 0 })
            {
                return ScheduleSaveResult.Fail(
                    conflict.Message,
                    conflict.Conflicts.Select(c => c.Message).ToList());
            }

            if (!string.IsNullOrWhiteSpace(conflict?.Message))
                return ScheduleSaveResult.Fail(conflict.Message);
        }
        catch (JsonException)
        {
            // Ниже вернём общий текст ошибки.
        }

        return ScheduleSaveResult.Fail($"Не удалось сохранить урок ({(int)response.StatusCode})");
    }

    public async Task<bool> CreateGroupAsync(string numberGroup, int corpusId, int specId, int courseId)
    {
        var response = await _http.PostAsJsonAsync("api/groups", new
        {
            NumberGroup = numberGroup,
            CorpusId = corpusId,
            SpecializationId = specId,
            CourseId = courseId
        });

        return response.IsSuccessStatusCode;
    }

    public async Task<bool> CreateCabinetAsync(string numCab)
    {
        var response = await _http.PostAsJsonAsync("api/cabinets", new { NumCab = numCab });
        return response.IsSuccessStatusCode;
    }

    public async Task<List<DisciplineDto>?> GetDisciplinesAsync() =>
        await _http.GetFromJsonAsync<List<DisciplineDto>>("api/disciplines");

    public async Task<bool> CreateDisciplineAsync(string name)
    {
        var response = await _http.PostAsJsonAsync("api/disciplines", new { NameDiscipline = name });
        return response.IsSuccessStatusCode;
    }

    public async Task<List<CabinetDto>?> GetCabinetsAsync() =>
        await _http.GetFromJsonAsync<List<CabinetDto>>("api/cabinets");

    public void Dispose()
    {
        _http.Dispose();
        _authHttp.Dispose();
    }
}
