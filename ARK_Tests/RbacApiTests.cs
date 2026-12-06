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
        var ids = await ApiTestHelpers.GetLookupIdsAsync(client);

        var auth = await ApiTestHelpers.LoginAsync(client, login);
        client.WithBearer(auth.AccessToken);

        var response = await client.PostAsJsonAsync("api/groups", new
        {
            NumberGroup = "TEST-1",
            CorpusId = ids.CorpusId,
            SpecializationId = ids.SpecializationId,
            CourseId = ids.CourseId
        });

        ApiTestHelpers.AssertForbidden(response);
    }

    [Fact]
    public async Task Cabinets_Create_IsAllowedForAdmin()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var response = await client.PostAsJsonAsync("api/cabinets", new
        {
            NumCab = "201",
            CorpusId = 0,
            TypeCabinetId = 0
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Cabinets_Create_IsForbiddenForMethodologist()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, "methodist");
        client.WithBearer(auth.AccessToken);

        var response = await client.PostAsJsonAsync("api/cabinets", new
        {
            NumCab = "202",
            CorpusId = 0,
            TypeCabinetId = 0
        });

        ApiTestHelpers.AssertForbidden(response);
    }

    [Fact]
    public async Task Groups_Create_IsAllowedForAdmin()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);
        var ids = await ApiTestHelpers.GetLookupIdsAsync(client);

        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var response = await client.PostAsJsonAsync("api/groups", new
        {
            NumberGroup = "TEST-1",
            CorpusId = ids.CorpusId,
            SpecializationId = ids.SpecializationId,
            CourseId = ids.CourseId
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Groups_Create_IsForbiddenForMethodologist()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);
        var ids = await ApiTestHelpers.GetLookupIdsAsync(client);

        var auth = await ApiTestHelpers.LoginAsync(client, "methodist");
        client.WithBearer(auth.AccessToken);

        var response = await client.PostAsJsonAsync("api/groups", new
        {
            NumberGroup = "TEST-2",
            CorpusId = ids.CorpusId,
            SpecializationId = ids.SpecializationId,
            CourseId = ids.CourseId
        });

        ApiTestHelpers.AssertForbidden(response);
    }

    [Theory]
    [InlineData("student")]
    [InlineData("methodist")]
    public async Task AdminArea_IsForbiddenForNonAdmins(string login)
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, login);
        client.WithBearer(auth.AccessToken);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("api/curricula")).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await client.GetAsync("api/buildings/1/dependencies")).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync("api/buildings", new { NameCorpus = "Новый" })).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync("api/lessontimes", new
            {
                CorpusId = 1,
                NumberLesson = "3",
                TimeStart = "11:00",
                TimeEnd = "11:45"
            })).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync("api/curricula", new
            {
                SpecializationId = 1,
                Year = 2026
            })).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync("api/specializations", new
            {
                CodeSpecialization = "23.02.06",
                NameSpecialization = "Тестовая"
            })).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync("api/subgroups", new
            {
                GroupId = 1,
                NumberSubgroup = "1"
            })).StatusCode);
    }
}
