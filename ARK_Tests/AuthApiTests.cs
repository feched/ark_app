using System.Net;
using System.Net.Http.Json;
using API_ARK.DTOs;
using Microsoft.Extensions.DependencyInjection;

namespace ARK_Tests;

public class AuthApiTests
{
    [Fact]
    public async Task Login_WithValidCredentials_ReturnsTokensAndRole()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var response = await client.PostAsJsonAsync("api/auth/login", new LoginRequest
        {
            Login = "methodist",
            Password = ApiFactory.TestPassword,
            RememberMe = true
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(body);
        Assert.False(string.IsNullOrWhiteSpace(body!.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(body.RefreshToken));
        Assert.Equal("Methodologist", body.Role);
        Assert.True(body.AccessTokenExpiresAt > DateTime.UtcNow);
        Assert.True(body.RefreshTokenExpiresAt > body.AccessTokenExpiresAt);
    }

    [Fact]
    public async Task Login_WithWrongPassword_ReturnsUnauthorized()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var response = await client.PostAsJsonAsync("api/auth/login", new LoginRequest
        {
            Login = "methodist",
            Password = "wrong-password"
        });

        ApiTestHelpers.AssertUnauthorized(response);
    }

    [Fact]
    public async Task Login_WithEmptyCredentials_ReturnsBadRequest()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var response = await client.PostAsJsonAsync("api/auth/login", new LoginRequest
        {
            Login = "",
            Password = ""
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData(true, 30)]
    [InlineData(false, 8.0 / 24.0)]
    public async Task Login_RefreshLifetime_DependsOnRememberMe(bool rememberMe, double expectedDays)
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var before = DateTime.UtcNow;
        var body = await ApiTestHelpers.LoginAsync(client, "student", rememberMe);
        var after = DateTime.UtcNow;

        var lifetime = body.RefreshTokenExpiresAt - before;
        var tolerance = TimeSpan.FromMinutes(2);

        Assert.InRange(
            lifetime,
            TimeSpan.FromDays(expectedDays) - tolerance,
            TimeSpan.FromDays(expectedDays) + (after - before) + tolerance);
    }

    [Fact]
    public async Task Refresh_RotatesToken_AndRejectsOldToken()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var login = await ApiTestHelpers.LoginAsync(client, "methodist", rememberMe: true);

        var refreshResponse = await ApiTestHelpers.PostRefreshAsync(client, login.RefreshToken);
        Assert.Equal(HttpStatusCode.OK, refreshResponse.StatusCode);

        var refreshed = await refreshResponse.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(refreshed);
        Assert.NotEqual(login.RefreshToken, refreshed!.RefreshToken);
        Assert.False(string.IsNullOrWhiteSpace(refreshed.AccessToken));

        var reuseResponse = await ApiTestHelpers.PostRefreshAsync(client, login.RefreshToken);
        ApiTestHelpers.AssertUnauthorized(reuseResponse);
    }

    [Fact]
    public async Task Logout_RevokesRefreshToken()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var login = await ApiTestHelpers.LoginAsync(client, "teacher", rememberMe: true);

        var logout = await ApiTestHelpers.PostLogoutAsync(client, login.RefreshToken);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        var refresh = await ApiTestHelpers.PostRefreshAsync(client, login.RefreshToken);
        ApiTestHelpers.AssertUnauthorized(refresh);
    }

    [Fact]
    public async Task Refresh_WithUnknownToken_ReturnsUnauthorized()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var response = await ApiTestHelpers.PostRefreshAsync(client, "not-a-real-token");
        ApiTestHelpers.AssertUnauthorized(response);
    }

    [Fact]
    public async Task Login_StoresOnlyHashedRefreshToken()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var login = await ApiTestHelpers.LoginAsync(client, "admin", rememberMe: true);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ARK_Infrastructure.Data.AppDbContext>();
        var session = Assert.Single(db.UserSessions);
        Assert.NotEqual(login.RefreshToken, session.TokenHash);
        Assert.Equal(64, session.TokenHash.Length);
        Assert.True(session.RememberMe);
    }
}
