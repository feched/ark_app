using System.Net;
using System.Net.Http.Json;

namespace ARK_Tests;

public class RbacApiTests
{
    [Fact]
    public async Task Groups_Get_IsAvailableAnonymously()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var response = await client.GetAsync("api/groups");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Lookups_AreAvailableAnonymously()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("api/lookups/courses")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("api/lookups/corpuses")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("api/lookups/specializations")).StatusCode);
    }

    [Fact]
    public async Task Disciplines_RequireAuthentication()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var response = await client.GetAsync("api/disciplines");
        ApiTestHelpers.AssertUnauthorized(response);
    }

    [Theory]
    [InlineData("student")]
    [InlineData("teacher")]
    public async Task Disciplines_Read_IsForbiddenForNonMethodologists(string login)
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, login);
        client.WithBearer(auth.AccessToken);

        var response = await client.GetAsync("api/disciplines");
        ApiTestHelpers.AssertForbidden(response);
    }

    [Theory]
    [InlineData("student")]
    [InlineData("teacher")]
    public async Task Cabinets_AreForbiddenForNonMethodologists(string login)
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, login);
        client.WithBearer(auth.AccessToken);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("api/cabinets")).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync("api/cabinets", new { NumCab = "101" })).StatusCode);
    }

    [Theory]
    [InlineData("student")]
    [InlineData("teacher")]
    public async Task Groups_Create_IsForbiddenForNonMethodologists(string login)
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, login);
        client.WithBearer(auth.AccessToken);

        var response = await client.PostAsJsonAsync("api/groups", new
        {
            NumberGroup = "TEST-1",
            CorpusId = 1,
            SpecializationId = 1,
            CourseId = 1
        });

        ApiTestHelpers.AssertForbidden(response);
    }

    [Theory]
    [InlineData("methodist")]
    [InlineData("admin")]
    public async Task Cabinets_Create_IsAllowedForMethodologistAndAdmin(string login)
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, login);
        client.WithBearer(auth.AccessToken);

        var response = await client.PostAsJsonAsync("api/cabinets", new
        {
            NumCab = "101",
            CorpusId = 0,
            TypeCabinetId = 0
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("methodist")]
    [InlineData("admin")]
    public async Task Groups_Create_IsAllowedForMethodologistAndAdmin(string login)
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, login);
        client.WithBearer(auth.AccessToken);

        var response = await client.PostAsJsonAsync("api/groups", new
        {
            NumberGroup = "TEST-1",
            CorpusId = 0,
            SpecializationId = 0,
            CourseId = 0
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
