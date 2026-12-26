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
        Assert.Equal("Тестов teacher", body.TeacherFullName);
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

    [Fact]
    public async Task DisciplineStats_CountsHoursLessonsReplacementsAndSubgroups()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var teacherId = await GetUserIdAsync(factory, "teacher");
        var today = DateOnly.FromDateTime(DateTime.Now);
        var past1 = today.AddDays(-14);
        var past2 = today.AddDays(-7);
        var future = today.AddDays(7);

        var (subgroup1, _) = await ScheduleTestData.AddSubgroupsAsync(factory, seed.Group1Id);

        await ScheduleTestData.AddEntryAsync(
            factory, 1, seed.Lesson1Id, seed.Group1Id, teacherId,
            seed.Cabinet1Id, seed.Discipline1Id, date: past1);
        await ScheduleTestData.AddEntryAsync(
            factory, 1, seed.Lesson2Id, seed.Group2Id, teacherId,
            seed.Cabinet2Id, seed.Discipline1Id, date: past2);
        await ScheduleTestData.AddEntryAsync(
            factory, 1, seed.Lesson1Id, seed.Group1Id, teacherId,
            seed.Cabinet1Id, seed.Discipline1Id, date: future);
        await ScheduleTestData.AddEntryAsync(
            factory, 1, seed.Lesson2Id, seed.Group1Id, teacherId,
            seed.Cabinet1Id, seed.Discipline1Id, date: past1, subgroupId: subgroup1);

        // Замена: основной преподаватель — коллега, заменяющий — наш teacher.
        var replacementId = await ScheduleTestData.AddEntryAsync(
            factory, 1, seed.Lesson1Id, seed.Group1Id, seed.Teacher1Id,
            seed.Cabinet1Id, seed.Discipline1Id, date: past2);
        await SetReplacementTeacherAsync(factory, replacementId, teacherId);

        // Другая дисциплина и чужой урок не должны попасть в выборку.
        await ScheduleTestData.AddEntryAsync(
            factory, 1, seed.Lesson1Id, seed.Group1Id, teacherId,
            seed.Cabinet1Id, seed.Discipline2Id, date: past1);
        await ScheduleTestData.AddEntryAsync(
            factory, 1, seed.Lesson1Id, seed.Group1Id, seed.Teacher2Id,
            seed.Cabinet1Id, seed.Discipline1Id, date: past1);

        using var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "teacher");
        client.WithBearer(auth.AccessToken);

        var response = await client.GetAsync(
            $"api/teacher/{teacherId}/disciplines/{seed.Discipline1Id}/stats");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stats = await response.Content.ReadFromJsonAsync<TeacherDisciplineStatsDto>();
        Assert.NotNull(stats);

        Assert.Equal(teacherId, stats!.TeacherId);
        Assert.Equal(seed.Discipline1Id, stats.DisciplineId);
        Assert.Equal("Математика", stats.Discipline);
        Assert.Equal(5, stats.TotalLessons);
        Assert.Equal(4, stats.CompletedLessons);
        // 1 урок = 1 академический час.
        Assert.Equal(5, stats.TotalHours);
        Assert.Equal(4, stats.CompletedHours);
        Assert.True(stats.IsSubgrouped);
        Assert.Equal(new[] { "101", "102" }, stats.Groups);
        Assert.Equal(5, stats.Lessons.Count);

        // Уроки отсортированы по дате, затем по номеру пары.
        Assert.Equal(
            stats.Lessons.OrderBy(l => l.Date, StringComparer.Ordinal)
                .ThenBy(l => l.LessonNumber)
                .Select(l => l.EntryId),
            stats.Lessons.Select(l => l.EntryId));

        var replacement = Assert.Single(stats.Lessons, l => l.IsReplacement);
        Assert.Equal(past2.ToString("yyyy-MM-dd"), replacement.Date);
        Assert.Equal("101", replacement.GroupNumber);
        Assert.Contains("Иванова", replacement.OriginalTeacher);
        Assert.Equal("09:00", replacement.TimeStart);
        Assert.Equal("09:45", replacement.TimeEnd);

        var subgroupLesson = Assert.Single(stats.Lessons, l => l.SubgroupNumber == "1");
        Assert.Equal(past1.ToString("yyyy-MM-dd"), subgroupLesson.Date);
        Assert.Equal("2", subgroupLesson.LessonNumber.ToString());

        Assert.Contains(stats.Lessons, l => l.Date == future.ToString("yyyy-MM-dd"));
        Assert.Equal("09:00", stats.Lessons[0].TimeStart);
    }

    [Fact]
    public async Task DisciplineStats_ForAnotherTeacher_IsForbidden()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);

        using var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "teacher");
        client.WithBearer(auth.AccessToken);

        var response = await client.GetAsync(
            $"api/teacher/{seed.Teacher1Id}/disciplines/{seed.Discipline1Id}/stats");

        ApiTestHelpers.AssertForbidden(response);
    }

    [Fact]
    public async Task DisciplineStats_WithoutToken_IsUnauthorized()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        using var client = ApiTestHelpers.CreateClient(factory);

        var response = await client.GetAsync(
            $"api/teacher/{seed.Teacher1Id}/disciplines/{seed.Discipline1Id}/stats");

        ApiTestHelpers.AssertUnauthorized(response);
    }

    [Fact]
    public async Task YearStats_ReturnsLessonCountsPerDay_ExcludingOtherYears()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var teacherId = await GetUserIdAsync(factory, "teacher");
        var year = DateTime.Now.Year;

        var jan10 = new DateOnly(year, 1, 10);
        var mar15 = new DateOnly(year, 3, 15);
        var may20 = new DateOnly(year, 5, 20);

        await ScheduleTestData.AddEntryAsync(
            factory, 1, seed.Lesson1Id, seed.Group1Id, teacherId,
            seed.Cabinet1Id, seed.Discipline1Id, date: jan10);
        await ScheduleTestData.AddEntryAsync(
            factory, 1, seed.Lesson2Id, seed.Group2Id, teacherId,
            seed.Cabinet2Id, seed.Discipline2Id, date: jan10);
        await ScheduleTestData.AddEntryAsync(
            factory, 1, seed.Lesson1Id, seed.Group1Id, teacherId,
            seed.Cabinet1Id, seed.Discipline1Id, date: mar15);

        // Замена тоже входит в годовую статистику преподавателя.
        var replacementId = await ScheduleTestData.AddEntryAsync(
            factory, 1, seed.Lesson2Id, seed.Group1Id, seed.Teacher1Id,
            seed.Cabinet1Id, seed.Discipline1Id, date: may20);
        await SetReplacementTeacherAsync(factory, replacementId, teacherId);

        // Уроки других лет игнорируются.
        await ScheduleTestData.AddEntryAsync(
            factory, 1, seed.Lesson1Id, seed.Group1Id, teacherId,
            seed.Cabinet1Id, seed.Discipline1Id,
            date: new DateOnly(year - 1, 12, 31));
        await ScheduleTestData.AddEntryAsync(
            factory, 1, seed.Lesson1Id, seed.Group1Id, teacherId,
            seed.Cabinet1Id, seed.Discipline1Id,
            date: new DateOnly(year + 1, 1, 2));

        using var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "teacher");
        client.WithBearer(auth.AccessToken);

        var response = await client.GetAsync(
            $"api/teacher/{teacherId}/year-stats?year={year}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stats = await response.Content.ReadFromJsonAsync<TeacherYearStatsDto>();
        Assert.NotNull(stats);

        Assert.Equal(teacherId, stats!.TeacherId);
        Assert.Equal(year, stats.Year);
        Assert.Equal(4, stats.TotalLessons);
        Assert.Equal(3, stats.Days.Count);
        Assert.Equal(2, stats.Days.Single(d => d.Date == jan10.ToString("yyyy-MM-dd")).LessonsCount);
        Assert.Equal(1, stats.Days.Single(d => d.Date == mar15.ToString("yyyy-MM-dd")).LessonsCount);
        Assert.Equal(1, stats.Days.Single(d => d.Date == may20.ToString("yyyy-MM-dd")).LessonsCount);
        Assert.DoesNotContain(stats.Days, d => d.Date.StartsWith((year - 1).ToString()));
        Assert.DoesNotContain(stats.Days, d => d.Date.StartsWith((year + 1).ToString()));
    }

    [Fact]
    public async Task YearStats_WithoutToken_IsUnauthorized_AndStudentIsForbidden()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);

        using var anonymous = ApiTestHelpers.CreateClient(factory);
        var unauthorized = await anonymous.GetAsync(
            $"api/teacher/{seed.Teacher1Id}/year-stats");
        ApiTestHelpers.AssertUnauthorized(unauthorized);

        using var studentClient = ApiTestHelpers.CreateClient(factory);
        var studentAuth = await ApiTestHelpers.LoginAsync(studentClient, "student");
        studentClient.WithBearer(studentAuth.AccessToken);
        var forbidden = await studentClient.GetAsync(
            $"api/teacher/{seed.Teacher1Id}/year-stats");
        ApiTestHelpers.AssertForbidden(forbidden);
    }

    [Fact]
    public async Task YearStats_ForAnotherTeacher_IsForbidden()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);

        using var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "teacher");
        client.WithBearer(auth.AccessToken);

        var response = await client.GetAsync(
            $"api/teacher/{seed.Teacher1Id}/year-stats");

        ApiTestHelpers.AssertForbidden(response);
    }

    [Fact]
    public async Task YearStats_AsMethodologist_IsAllowed()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);

        using var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "methodist");
        client.WithBearer(auth.AccessToken);

        var response = await client.GetAsync(
            $"api/teacher/{seed.Teacher1Id}/year-stats?year=2026");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task SetReplacementTeacherAsync(
        ApiFactory factory,
        int entryId,
        int replacementTeacherId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var entry = await db.ScheduleEntries.FirstAsync(e => e.Id == entryId);
        entry.ReplacementTeacherId = replacementTeacherId;
        await db.SaveChangesAsync();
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
