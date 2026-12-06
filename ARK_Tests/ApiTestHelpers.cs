using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using API_ARK.DTOs;

namespace ARK_Tests;

/// <summary>Общие шаги для интеграционных тестов API.</summary>
public static class ApiTestHelpers
{
    public static async Task<LoginResponse> LoginAsync(
        HttpClient client,
        string login,
        bool rememberMe = false)
    {
        var response = await client.PostAsJsonAsync("api/auth/login", new LoginRequest
        {
            Login = login,
            Password = ApiFactory.TestPassword,
            RememberMe = rememberMe
        });

        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(result);
        return result!;
    }

    public static HttpClient WithBearer(this HttpClient client, string accessToken)
    {
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    public static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    public static async Task<HttpResponseMessage> PostRefreshAsync(
        HttpClient client,
        string refreshToken) =>
        await client.PostAsJsonAsync("api/auth/refresh", new RefreshRequest
        {
            RefreshToken = refreshToken
        });

    public static async Task<HttpResponseMessage> PostLogoutAsync(
        HttpClient client,
        string refreshToken) =>
        await client.PostAsJsonAsync("api/auth/logout", new LogoutRequest
        {
            RefreshToken = refreshToken
        });

    public static async Task<ApiFactory> CreateSeededFactoryAsync()
    {
        var factory = new ApiFactory();
        await factory.SeedAsync();
        return factory;
    }

    public static HttpClient CreateClient(ApiFactory factory) =>
        factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });

    public static void AssertUnauthorized(HttpResponseMessage response) =>
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

    public static void AssertForbidden(HttpResponseMessage response) =>
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

    public static async Task<LookupIds> GetLookupIdsAsync(HttpClient client)
    {
        var corpuses = await ReadJsonAsync(await client.GetAsync("api/lookups/corpuses"));
        var courses = await ReadJsonAsync(await client.GetAsync("api/lookups/courses"));
        var specializations = await ReadJsonAsync(await client.GetAsync("api/lookups/specializations"));

        return new LookupIds(
            corpuses[0].GetProperty("id").GetInt32(),
            courses[0].GetProperty("id").GetInt32(),
            specializations[0].GetProperty("id").GetInt32());
    }
}

public sealed record LookupIds(int CorpusId, int CourseId, int SpecializationId);
