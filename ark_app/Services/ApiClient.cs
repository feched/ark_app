using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using ark_app.Models;

namespace ark_app.Services;

public sealed partial class ApiClient : IApiClient, IDisposable
{
    private const string DefaultBaseUrl = "https://localhost:7015/";
    private const string ApiUrlEnvironmentVariable = "EDUCORE_API_URL";
    private const string AllowSelfSignedEnvironmentVariable = "EDUCORE_ALLOW_SELF_SIGNED";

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

    public ApiClient(TokenStorage storage, string? baseUrl = null)
    {
        _storage = storage;

        // Единый exe-лаунчер поднимает API внутри процесса на свободном порту
        // и передаёт адрес через переменную окружения EDUCORE_API_URL.
        var effectiveBaseUrl = string.IsNullOrWhiteSpace(baseUrl)
            ? Environment.GetEnvironmentVariable(ApiUrlEnvironmentVariable) ?? DefaultBaseUrl
            : baseUrl;
        if (!effectiveBaseUrl.EndsWith('/'))
            effectiveBaseUrl += "/";

        var allowSelfSigned = IsSelfSignedAllowedByEnvironment();

        _authHttp = new HttpClient(CreateHandler(allowSelfSigned))
        {
            BaseAddress = new Uri(effectiveBaseUrl),
            Timeout = TimeSpan.FromSeconds(30)
        };

        var authHandler = new AuthMessageHandler(() => _accessToken, RefreshTokensAsync)
        {
            InnerHandler = new StartupResilienceHandler
            {
                InnerHandler = CreateHandler(allowSelfSigned)
            }
        };

        _http = new HttpClient(authHandler)
        {
            BaseAddress = new Uri(effectiveBaseUrl),
            Timeout = TimeSpan.FromSeconds(30)
        };
    }

    /// <summary>
    /// Проверка SSL-сертификата сервера включена всегда. Послабление для
    /// локального самоподписанного сертификата включается только явным
    /// согласием разработчика: переменная окружения EDUCORE_ALLOW_SELF_SIGNED=1
    /// (или true). Без неё используется строгая системная проверка.
    /// </summary>
    internal static bool IsSelfSignedAllowedByEnvironment() =>
        IsSelfSignedAllowed(Environment.GetEnvironmentVariable(AllowSelfSignedEnvironmentVariable));

    internal static bool IsSelfSignedAllowed(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        (value.Trim() == "1" ||
         string.Equals(value.Trim(), "true", StringComparison.OrdinalIgnoreCase));

    internal static HttpClientHandler CreateHandler(bool allowSelfSigned)
    {
        var handler = new HttpClientHandler();

        // По умолчанию HttpClientHandler проверяет сертификат по системным правилам.
        // Для локальной разработки (сертификат Visual Studio) допускается явный
        // opt-in через EDUCORE_ALLOW_SELF_SIGNED=1, и только для loopback-адреса
        // с самоподписанным сертификатом.
        if (allowSelfSigned)
            handler.ServerCertificateCustomValidationCallback = ValidateSelfSignedLoopbackCertificate;

        return handler;
    }

    private static bool ValidateSelfSignedLoopbackCertificate(
        HttpRequestMessage request,
        X509Certificate2? certificate,
        X509Chain? chain,
        SslPolicyErrors sslPolicyErrors)
    {
        if (sslPolicyErrors == SslPolicyErrors.None)
            return true;

        if (sslPolicyErrors != SslPolicyErrors.RemoteCertificateChainErrors)
            return false;

        if (certificate is null || request.RequestUri is null)
            return false;

        if (!IsLoopbackHost(request.RequestUri.Host))
            return false;

        // Самоподписанный сертификат: издатель совпадает с владельцем.
        return certificate.SubjectName.RawData.AsSpan()
            .SequenceEqual(certificate.IssuerName.RawData);
    }

    private static bool IsLoopbackHost(string host)
    {
        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
            return true;

        return IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address);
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

    public async Task<GroupScheduleDto?> GetGroupScheduleAsync(
        int groupId,
        DateTime? date = null,
        int? semester = null)
    {
        var query = new List<string>();
        if (date.HasValue)
            query.Add($"date={date.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");
        if (semester.HasValue)
            query.Add($"semester={semester.Value}");

        var suffix = query.Count > 0 ? $"?{string.Join("&", query)}" : string.Empty;
        return await _http.GetFromJsonAsync<GroupScheduleDto>($"api/schedule/group/{groupId}{suffix}");
    }

    public async Task<TeacherScheduleDto?> GetMyTeacherScheduleAsync(
        DateTime? date = null,
        int? semester = null)
    {
        var query = new List<string>();
        if (date.HasValue)
            query.Add($"date={date.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");
        if (semester.HasValue)
            query.Add($"semester={semester.Value}");

        var suffix = query.Count > 0 ? $"?{string.Join("&", query)}" : string.Empty;
        return await _http.GetFromJsonAsync<TeacherScheduleDto>($"api/schedule/teacher/me{suffix}");
    }

    public async Task<ScheduleCurriculumDto?> GetScheduleCurriculumAsync(int groupId, int semester) =>
        await _http.GetFromJsonAsync<ScheduleCurriculumDto>(
            $"api/schedule/curriculum?groupId={groupId}&semester={semester}");

    public async Task<RemainingHoursDto?> GetRemainingHoursAsync(
        int groupId,
        int disciplineId,
        int semester) =>
        await _http.GetFromJsonAsync<RemainingHoursDto>(
            $"api/schedule/remaining-hours?groupId={groupId}&disciplineId={disciplineId}&semester={semester}");

    public async Task<CorpusScheduleDto?> GetCorpusScheduleAsync(
        int corpusId,
        DateTime date,
        int? semester = null)
    {
        var suffix = semester.HasValue ? $"&semester={semester.Value}" : string.Empty;
        return await _http.GetFromJsonAsync<CorpusScheduleDto>(
            $"api/schedule/corpus/{corpusId}?date={date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}{suffix}");
    }

    public async Task<TeacherDisciplinesDto?> GetTeacherDisciplinesAsync(int teacherId) =>
        await _http.GetFromJsonAsync<TeacherDisciplinesDto>($"api/teacher/{teacherId}/disciplines");

    public async Task<List<ScheduleLessonDto>?> GetLessonsAsync(int corpusId) =>
        await _http.GetFromJsonAsync<List<ScheduleLessonDto>>($"api/lookups/lessons?corpusId={corpusId}");

    public async Task<List<TeacherDto>?> GetTeachersAsync(
        int? disciplineId = null,
        int? groupId = null,
        int? subgroupId = null,
        string? lessonType = null,
        int? semester = null)
    {
        var query = new List<string>();
        if (disciplineId.HasValue)
            query.Add($"disciplineId={disciplineId.Value}");
        if (groupId.HasValue)
            query.Add($"groupId={groupId.Value}");
        if (subgroupId.HasValue)
            query.Add($"subgroupId={subgroupId.Value}");
        if (!string.IsNullOrWhiteSpace(lessonType))
            query.Add($"lessonType={Uri.EscapeDataString(lessonType)}");
        if (semester.HasValue)
            query.Add($"semester={semester.Value}");

        var suffix = query.Count > 0 ? $"?{string.Join("&", query)}" : string.Empty;
        return await _http.GetFromJsonAsync<List<TeacherDto>>($"api/lookups/teachers{suffix}");
    }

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

    public Task<ApiResult> DeleteScheduleEntryAsync(int id) =>
        SendAsync(HttpMethod.Delete, $"api/schedule/{id}", null);

    public async Task<ScheduleSpecialResult> PlaceScheduleSpecialAsync(ScheduleSpecialRequest request)
    {
        var response = await _http.PostAsJsonAsync("api/schedule/special", request);
        if (!response.IsSuccessStatusCode)
            return ScheduleSpecialResult.Fail(await ReadErrorAsync(response));

        var placement = await response.Content.ReadFromJsonAsync<ScheduleSpecialPlacementDto>(JsonOptions);
        return placement is null
            ? ScheduleSpecialResult.Fail("Сервер вернул пустой ответ.")
            : ScheduleSpecialResult.Ok(placement, "Событие размещено.");
    }

    public Task<ApiResult> RemoveScheduleSpecialAsync(
        DateOnly date,
        int groupId,
        string kind,
        string? practiceType = null,
        int? entryId = null)
    {
        var url = $"api/schedule/special?date={date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}" +
                  $"&groupId={groupId}&kind={Uri.EscapeDataString(kind)}";
        if (!string.IsNullOrWhiteSpace(practiceType))
            url += $"&practiceType={Uri.EscapeDataString(practiceType)}";
        if (entryId.HasValue)
            url += $"&entryId={entryId.Value}";
        return SendAsync(HttpMethod.Delete, url, null);
    }

    /// <summary>Назначает заменяющего преподавателя на урок (M18).</summary>
    public Task<ApiResult> SetScheduleReplacementAsync(int entryId, int teacherId) =>
        SendAsync(
            HttpMethod.Put,
            $"api/schedule/{entryId}/replacement",
            new { TeacherId = teacherId });

    /// <summary>Снимает замену с урока (M18).</summary>
    public Task<ApiResult> RemoveScheduleReplacementAsync(int entryId) =>
        SendAsync(HttpMethod.Delete, $"api/schedule/{entryId}/replacement", null);

    public async Task<ScheduleDraftResult> GenerateScheduleDraftAsync(
        int groupId,
        int semester,
        DateTime? date = null)
    {
        var response = await _http.PostAsJsonAsync("api/schedule/generate-draft", new
        {
            groupId,
            semesterNumber = semester,
            date = date.HasValue ? DateOnly.FromDateTime(date.Value) : (DateOnly?)null
        });

        if (!response.IsSuccessStatusCode)
            return ScheduleDraftResult.Fail(await ReadErrorAsync(response));

        var draft = await response.Content.ReadFromJsonAsync<ScheduleDraftDto>(JsonOptions);
        return draft is null
            ? ScheduleDraftResult.Fail("Сервер вернул пустой черновик.")
            : ScheduleDraftResult.Ok(draft);
    }

    public async Task<ScheduleSaveResult> SaveScheduleDraftAsync(
        List<ScheduleEntryRequest> lessons)
    {
        var response = await _http.PostAsJsonAsync("api/schedule/save-draft", new { lessons });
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

    // --- Административный модуль M3 ---

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public Task<List<UserDto>?> GetUsersAsync() => GetListAsync<UserDto>("api/users");

    public Task<List<RoleDto>?> GetRolesAsync() => GetListAsync<RoleDto>("api/users/roles");

    public Task<ApiResult> CreateUserAsync(CreateUserRequest request) =>
        SendAsync(HttpMethod.Post, "api/users", request);

    public Task<ApiResult> UpdateUserAsync(int id, UpdateUserRequest request) =>
        SendAsync(HttpMethod.Put, $"api/users/{id}", request);

    public Task<List<BuildingDto>?> GetBuildingsAsync() =>
        GetListAsync<BuildingDto>("api/buildings");

    public Task<ApiResult> CreateBuildingAsync(CorpusRequest request) =>
        SendAsync(HttpMethod.Post, "api/buildings", request);

    public Task<ApiResult> UpdateBuildingAsync(int id, CorpusRequest request) =>
        SendAsync(HttpMethod.Put, $"api/buildings/{id}", request);

    public Task<List<LessonTimeDto>?> GetLessonTimesAsync(int? corpusId = null) =>
        GetListAsync<LessonTimeDto>(corpusId.HasValue
            ? $"api/lessontimes?corpusId={corpusId.Value}"
            : "api/lessontimes");

    public Task<ApiResult> CreateLessonTimeAsync(LessonTimeRequest request) =>
        SendAsync(HttpMethod.Post, "api/lessontimes", request);

    public Task<ApiResult> UpdateLessonTimeAsync(int id, LessonTimeRequest request) =>
        SendAsync(HttpMethod.Put, $"api/lessontimes/{id}", request);

    public Task<ApiResult> CreateGroupAdminAsync(string numberGroup, int corpusId, int specId, int courseId) =>
        SendAsync(HttpMethod.Post, "api/groups", new
        {
            NumberGroup = numberGroup,
            CorpusId = corpusId,
            SpecializationId = specId,
            CourseId = courseId
        });

    public Task<ApiResult> UpdateGroupAsync(int id, string numberGroup, int corpusId, int specId, int courseId) =>
        SendAsync(HttpMethod.Put, $"api/groups/{id}", new
        {
            NumberGroup = numberGroup,
            CorpusId = corpusId,
            SpecializationId = specId,
            CourseId = courseId
        });

    public Task<ApiResult> CreateCabinetAdminAsync(CabinetRequest request) =>
        SendAsync(HttpMethod.Post, "api/cabinets", request);

    public Task<ApiResult> UpdateCabinetAsync(int id, CabinetRequest request) =>
        SendAsync(HttpMethod.Put, $"api/cabinets/{id}", request);

    public Task<ApiResult> CreateDisciplineAdminAsync(DisciplineRequest request) =>
        SendAsync(HttpMethod.Post, "api/disciplines", request);

    public Task<ApiResult> UpdateDisciplineAsync(int id, DisciplineRequest request) =>
        SendAsync(HttpMethod.Put, $"api/disciplines/{id}", request);

    public Task<ApiResult> CreateSpecializationAsync(SpecializationRequest request) =>
        SendAsync(HttpMethod.Post, "api/specializations", request);

    public Task<ApiResult> UpdateSpecializationAsync(int id, SpecializationRequest request) =>
        SendAsync(HttpMethod.Put, $"api/specializations/{id}", request);

    public Task<List<SubgroupDto>?> GetSubgroupsAsync(int? groupId = null) =>
        GetListAsync<SubgroupDto>(groupId.HasValue
            ? $"api/subgroups?groupId={groupId.Value}"
            : "api/subgroups");

    public Task<ApiResult> CreateSubgroupAsync(SubgroupRequest request) =>
        SendAsync(HttpMethod.Post, "api/subgroups", request);

    public Task<ApiResult> UpdateSubgroupAsync(int id, SubgroupRequest request) =>
        SendAsync(HttpMethod.Put, $"api/subgroups/{id}", request);

    public Task<List<CabinetTypeDto>?> GetCabinetTypesAsync() =>
        GetListAsync<CabinetTypeDto>("api/cabinets/types");

    public Task<List<CurriculumDto>?> GetCurriculaAsync() =>
        GetListAsync<CurriculumDto>("api/curricula");

    public async Task<CurriculumDetailDto?> GetCurriculumAsync(int id)
    {
        var response = await _http.GetAsync($"api/curricula/{id}");
        if (!response.IsSuccessStatusCode)
            return null;

        return await response.Content.ReadFromJsonAsync<CurriculumDetailDto>(JsonOptions);
    }

    public Task<ApiResult> CreateCurriculumAsync(CurriculumRequest request) =>
        SendAsync(HttpMethod.Post, "api/curricula", request);

    public Task<ApiResult> UpdateCurriculumAsync(int id, CurriculumRequest request) =>
        SendAsync(HttpMethod.Put, $"api/curricula/{id}", request);

    public Task<ApiResult> AddCurriculumItemAsync(int curriculumId, CurriculumItemRequest request) =>
        SendAsync(HttpMethod.Post, $"api/curricula/{curriculumId}/items", request);

    public Task<ApiResult> UpdateCurriculumItemAsync(int itemId, CurriculumItemRequest request) =>
        SendAsync(HttpMethod.Put, $"api/curricula/items/{itemId}", request);

    public Task<ApiResult> DeleteCurriculumItemAsync(int itemId) =>
        SendAsync(HttpMethod.Delete, $"api/curricula/items/{itemId}", null);

    public async Task<CurriculumImportPreviewResult> ImportCurriculumPreviewAsync(
        int curriculumId,
        string fileName,
        byte[] fileBytes)
    {
        try
        {
            using var form = new MultipartFormDataContent();
            using var fileContent = new ByteArrayContent(fileBytes);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue(
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
            form.Add(fileContent, "file", fileName);

            var response = await _http.PostAsync(
                $"api/curricula/import?curriculumId={curriculumId}",
                form);

            if (!response.IsSuccessStatusCode)
                return CurriculumImportPreviewResult.Fail(await ReadErrorAsync(response));

            var preview = await response.Content
                .ReadFromJsonAsync<CurriculumImportPreviewDto>(JsonOptions);

            return preview is null
                ? CurriculumImportPreviewResult.Fail("Сервер вернул пустой ответ импорта")
                : CurriculumImportPreviewResult.Ok(preview);
        }
        catch (HttpRequestException)
        {
            return CurriculumImportPreviewResult.Fail(
                "Не удалось подключиться к API для импорта файла.");
        }
        catch (TaskCanceledException)
        {
            return CurriculumImportPreviewResult.Fail(
                "Импорт занял слишком много времени. Попробуйте ещё раз.");
        }
    }

    public Task<ApiResult> ConfirmCurriculumImportAsync(CurriculumImportConfirmRequest request) =>
        SendAsync(HttpMethod.Post, "api/curricula/import/confirm", request);

    public async Task<DependencyInfo?> GetDependenciesAsync(string resource, int id)
    {
        var response = await _http.GetAsync($"api/{resource}/{id}/dependencies");
        if (!response.IsSuccessStatusCode)
            return null;

        return await response.Content.ReadFromJsonAsync<DependencyInfo>(JsonOptions);
    }

    public Task<ApiResult> DeleteAsync(string resource, int id, bool cascade = false) =>
        SendAsync(HttpMethod.Delete,
            $"api/{resource}/{id}?cascade={(cascade ? "true" : "false")}",
            null);

    public async Task<List<WorkloadDto>?> GetWorkloadsAsync(
        int? teacherId = null,
        int? disciplineId = null)
    {
        var query = new List<string>();
        if (teacherId.HasValue)
            query.Add($"teacherId={teacherId.Value}");
        if (disciplineId.HasValue)
            query.Add($"disciplineId={disciplineId.Value}");

        var suffix = query.Count > 0 ? $"?{string.Join("&", query)}" : string.Empty;
        return await GetListAsync<WorkloadDto>($"api/workloads{suffix}");
    }

    public Task<ApiResult> CreateWorkloadAsync(WorkloadRequest request) =>
        SendAsync(HttpMethod.Post, "api/workloads", request);

    public Task<ApiResult> DeleteWorkloadAsync(int id) =>
        SendAsync(HttpMethod.Delete, $"api/workloads/{id}", null);

    public Task<List<TeacherSpecializationDto>?> GetTeacherSpecializationsAsync(
        int? teacherId = null) =>
        GetListAsync<TeacherSpecializationDto>(teacherId.HasValue
            ? $"api/workloads/specializations?teacherId={teacherId.Value}"
            : "api/workloads/specializations");

    public Task<ApiResult> CreateTeacherSpecializationAsync(
        TeacherSpecializationRequest request) =>
        SendAsync(HttpMethod.Post, "api/workloads/specializations", request);

    public Task<ApiResult> DeleteTeacherSpecializationAsync(int id) =>
        SendAsync(HttpMethod.Delete, $"api/workloads/specializations/{id}", null);

    // --- Классные руководители групп (M17) ---

    public Task<List<ClassTeacherDto>?> GetClassTeachersAsync() =>
        GetListAsync<ClassTeacherDto>("api/class-teachers");

    public Task<ApiResult> AssignClassTeacherAsync(int groupId, int teacherId) =>
        SendAsync(HttpMethod.Put, $"api/class-teachers/{groupId}", new { TeacherId = teacherId });

    public Task<ApiResult> UnassignClassTeacherAsync(int groupId) =>
        SendAsync(HttpMethod.Delete, $"api/class-teachers/{groupId}", null);

    // --- Сообщения преподавателей методистам ---

    public Task<List<NoteRecipientDto>?> GetNoteRecipientsAsync() =>
        GetListAsync<NoteRecipientDto>("api/notes/recipients");

    public Task<ApiResult> SendNoteAsync(int recipientId, string text) =>
        SendAsync(HttpMethod.Post, "api/notes", new { RecipientId = recipientId, Text = text });

    public async Task<NoteInboxDto?> GetNoteInboxAsync()
    {
        var response = await _http.GetAsync("api/notes/inbox");
        if (!response.IsSuccessStatusCode)
            return null;

        return await response.Content.ReadFromJsonAsync<NoteInboxDto>(JsonOptions);
    }

    public Task<List<NoteDto>?> GetSentNotesAsync() =>
        GetListAsync<NoteDto>("api/notes/sent");

    public async Task<int> GetUnreadNoteCountAsync()
    {
        var response = await _http.GetAsync("api/notes/unread-count");
        if (!response.IsSuccessStatusCode)
            return 0;

        using var document = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync());
        return document.RootElement.TryGetProperty("count", out var count)
            ? count.GetInt32()
            : 0;
    }

    public Task<ApiResult> MarkNoteReadAsync(int id) =>
        SendAsync(HttpMethod.Post, $"api/notes/{id}/read", null);

    private async Task<List<T>?> GetListAsync<T>(string url)
    {
        var response = await _http.GetAsync(url);
        if (!response.IsSuccessStatusCode)
            return null;

        return await response.Content.ReadFromJsonAsync<List<T>>(JsonOptions);
    }

    private async Task<ApiResult> SendAsync(HttpMethod method, string url, object? body)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
            request.Content = JsonContent.Create(body);

        var response = await _http.SendAsync(request);
        if (response.IsSuccessStatusCode)
            return ApiResult.Ok();

        return ApiResult.Fail(await ReadErrorAsync(response));
    }

    private static async Task<string> ReadErrorAsync(HttpResponseMessage response)
    {
        try
        {
            var json = await response.Content.ReadAsStringAsync();
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.TryGetProperty("message", out var message))
                return message.GetString() ?? $"Ошибка {(int)response.StatusCode}";
        }
        catch (JsonException)
        {
            // Ниже вернём общий текст ошибки.
        }

        return $"Ошибка {(int)response.StatusCode}";
    }

    public void Dispose()
    {
        _http.Dispose();
        _authHttp.Dispose();
    }
}
