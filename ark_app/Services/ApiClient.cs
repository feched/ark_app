using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using ark_app.Models;

namespace ark_app.Services;

public class ApiClient
{
    private readonly HttpClient _http;
    public string? Token { get; private set; }
    public string? CurrentUserRole { get; private set; }

    public ApiClient()
    {
        // ВАЖНО: Отключаем проверку SSL, так как сертификат Visual Studio самоподписанный
        var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (message, cert, chain, errors) => true
        };

        _http = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://localhost:7015/") // Убедитесь, что порт совпадает!
        };
    }

    public async Task<bool> LoginAsync(string login, string password)
    {
        var request = new LoginRequest { Login = login, Password = password };

        // Отправляем POST запрос на /api/auth/login
        var response = await _http.PostAsJsonAsync("api/auth/login", request);

        if (!response.IsSuccessStatusCode)
            return false;

        var result = await response.Content.ReadFromJsonAsync<LoginResponse>();

        if (result != null)
        {
            Token = result.AccessToken;
            CurrentUserRole = result.Role;

            // Сохраняем токен для будущих запросов (например, когда будем запрашивать группы)
            _http.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", Token);
            return true;
        }

        return false;
    }

    public async Task<List<GroupDto>?> GetGroupsAsync()
    {
        var response = await _http.GetAsync("api/groups");

        // Выводим в консоль статус ответа
        System.Diagnostics.Debug.WriteLine($"СТАТУС ОТВЕТА: {response.StatusCode}");

        if (!response.IsSuccessStatusCode) return null;

        var json = await response.Content.ReadAsStringAsync();

        // Выводим в консоль сам JSON
        System.Diagnostics.Debug.WriteLine($"JSON ОТ СЕРВЕРА: {json}");

        return System.Text.Json.JsonSerializer.Deserialize<List<GroupDto>>(json,
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
    }

    public async Task<List<CorpusDto>?> GetCorpusesAsync() =>
    await _http.GetFromJsonAsync<List<CorpusDto>>("api/lookups/corpuses");

    public async Task<List<CourseDto>?> GetCoursesAsync() =>
        await _http.GetFromJsonAsync<List<CourseDto>>("api/lookups/courses");

    public async Task<List<SpecializationDto>?> GetSpecializationsAsync() =>
        await _http.GetFromJsonAsync<List<SpecializationDto>>("api/lookups/specializations");

    // метод для получения корпусов (чтобы заполнить верхний ComboBox)
    public async Task<List<ScheduleItemDto>?> GetGroupScheduleAsync(int groupId) =>
        await _http.GetFromJsonAsync<List<ScheduleItemDto>>($"api/schedule/group/{groupId}");

    public async Task<bool> CreateGroupAsync(string numberGroup, int corpusId, int specId, int courseId)
    {
        var request = new
        {
            NumberGroup = numberGroup,
            CorpusId = corpusId,
            SpecializationId = specId,
            CourseId = courseId
        };

        var response = await _http.PostAsJsonAsync("api/groups", request);

        // Для отладки выведем, что ответил сервер, если будет ошибка
        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadAsStringAsync();
            System.Diagnostics.Debug.WriteLine($"Ошибка при создании группы: {error}");
        }

        return response.IsSuccessStatusCode;
    }


    public async Task<bool> CreateCabinetAsync(string numCab)
    {
        // Пока мы не сделали выбор корпуса и типа в интерфейсе, 
        // отправляем только номер. В базе остальные поля будут null (это разрешено схемой).
        var response = await _http.PostAsJsonAsync("api/cabinets", new { NumCab = numCab });
        return response.IsSuccessStatusCode;
    }

    // --- МЕТОДЫ ДЛЯ ДИСЦИПЛИН ---
    public async Task<List<DisciplineDto>?> GetDisciplinesAsync() =>
        await _http.GetFromJsonAsync<List<DisciplineDto>>("api/disciplines");

    public async Task<bool> CreateDisciplineAsync(string name)
    {
        var response = await _http.PostAsJsonAsync("api/disciplines", new { NameDiscipline = name });
        return response.IsSuccessStatusCode;
    }

    // --- МЕТОДЫ ДЛЯ КАБИНЕТОВ ---
    public async Task<List<CabinetDto>?> GetCabinetsAsync() =>
        await _http.GetFromJsonAsync<List<CabinetDto>>("api/cabinets");


}