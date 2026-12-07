using System.Net;
using System.Net.Http.Json;
using API_ARK.DTOs;
using ARK_Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ARK_Tests;

public class TeacherScheduleApiTests
{
    [Fact]
    public async Task TeacherMe_UsesJwtIdentity_AndReturnsFullLessonInfo()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var teacherId = await GetUserIdAsync(factory, "teacher");

        await ScheduleTestData.AddEntryAsync(
            factory, 2, seed.Lesson1Id, seed.Group1Id,
            teacherId, seed.Cabinet1Id, seed.Discipline1Id);
        await ScheduleTestData.AddEntryAsync(
            factory, 4, seed.Lesson2Id, seed.Group2Id,
            teacherId, seed.Cabinet2Id, seed.Discipline2Id);

        // Урок другого преподавателя не должен попасть в личное расписание.
        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id,
            seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id);

        using var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "teacher");
        client.WithBearer(auth.AccessToken);

        var response = await client.GetAsync(
            "api/schedule/teacher/me?date=2026-12-02&semester=1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<TeacherScheduleDto>();
        Assert.NotNull(body);
        Assert.Equal(teacherId, body!.TeacherId);
        Assert.Equal("teacher Тестов", body.TeacherFullName);
        Assert.Equal(1, body.SemesterNumber);
        Assert.Equal(6, body.Days.Count);
        Assert.Contains("Математика", body.Disciplines);
        Assert.Contains("Информатика", body.Disciplines);

        var tuesday = Assert.Single(body.Days.Single(d => d.DayOfWeek == 2).Entries);
        Assert.Equal("Математика", tuesday.Discipline);
        Assert.Equal("101", tuesday.GroupNumber);
        Assert.Equal("101", tuesday.Cabinet);
        Assert.Equal("09:00", tuesday.TimeStart);
        Assert.Equal("09:45", tuesday.TimeEnd);

        var thursday = Assert.Single(body.Days.Single(d => d.DayOfWeek == 4).Entries);
        Assert.Equal("Информатика", thursday.Discipline);
        Assert.Equal("102", thursday.Cabinet);

        Assert.Empty(body.Days.Single(d => d.DayOfWeek == 3).Entries);
    }

    [Fact]
    public async Task TeacherMe_WithoutToken_ReturnsUnauthorized()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var response = await client.GetAsync("api/schedule/teacher/me");

        ApiTestHelpers.AssertUnauthorized(response);
    }

    [Fact]
    public async Task TeacherMe_AsStudent_IsForbidden()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "student");
        client.WithBearer(auth.AccessToken);

        var response = await client.GetAsync("api/schedule/teacher/me");

        ApiTestHelpers.AssertForbidden(response);
    }

    [Fact]
    public async Task TeacherById_AsTeacher_IsForbidden()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);

        using var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "teacher");
        client.WithBearer(auth.AccessToken);

        var response = await client.GetAsync(
            $"api/schedule/teacher/{seed.Teacher1Id}");

        ApiTestHelpers.AssertForbidden(response);
    }

    private static async Task<int> GetUserIdAsync(ApiFactory factory, string login)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Users
            .Where(u => u.Login == login)
            .Select(u => u.Id)
            .SingleAsync();
    }
}
