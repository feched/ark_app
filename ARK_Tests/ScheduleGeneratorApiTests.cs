using System.Net;
using System.Net.Http.Json;
using API_ARK.DTOs;
using ARK_Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ARK_Tests;

public class ScheduleGeneratorApiTests
{
    [Fact]
    public async Task GenerateDraft_ReturnsLessonsWithoutSaving()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 4);

        using var client = await MethodistClientAsync(factory);

        var response = await client.PostAsJsonAsync("api/schedule/generate-draft", new
        {
            groupId = seed.Group1Id,
            semesterNumber = 1
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<GenerateDraftResponse>();
        Assert.NotNull(body);
        Assert.True(body!.HasPlan);
        Assert.Equal(2, body.GeneratedLessons.Count);
        Assert.Empty(body.FailedLessons);
        Assert.All(body.GeneratedLessons, lesson =>
        {
            Assert.Equal(seed.Group1Id, lesson.GroupId);
            Assert.Equal(1, lesson.SemesterNumber);
            Assert.True(lesson.CabinetId > 0);
            Assert.True(lesson.TeacherId > 0);
        });

        Assert.Equal(0, await CountEntriesAsync(factory));
    }

    [Fact]
    public async Task GenerateDraft_WithoutCabinets_ReturnsFailedLessons()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 4);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Cabinets.RemoveRange(await db.Cabinets.ToListAsync());
            await db.SaveChangesAsync();
        }

        using var client = await MethodistClientAsync(factory);

        var body = await client.PostAsJsonAsync("api/schedule/generate-draft", new
        {
            groupId = seed.Group1Id,
            semesterNumber = 1
        });

        var result = await body.Content.ReadFromJsonAsync<GenerateDraftResponse>();
        Assert.NotNull(result);
        Assert.Empty(result!.GeneratedLessons);
        var failure = Assert.Single(result.FailedLessons);
        Assert.Equal(2, failure.RequiredLessons);
        Assert.Equal(0, failure.PlacedLessons);
        Assert.Contains("аудитори", failure.Reason);
    }

    [Fact]
    public async Task SaveDraft_PersistsGeneratedLessons()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 4);

        using var client = await MethodistClientAsync(factory);

        var draft = await client.PostAsJsonAsync("api/schedule/generate-draft", new
        {
            groupId = seed.Group1Id,
            semesterNumber = 1
        });
        var generated = await draft.Content.ReadFromJsonAsync<GenerateDraftResponse>();

        var response = await client.PostAsJsonAsync("api/schedule/save-draft", new SaveDraftRequest
        {
            Lessons = generated!.GeneratedLessons.Select(ToRequest).ToList()
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(2, await CountEntriesAsync(factory));

        var schedule = await client.GetFromJsonAsync<GroupScheduleDto>(
            $"api/schedule/group/{seed.Group1Id}?semester=1");
        Assert.NotNull(schedule);
        Assert.Equal(
            2,
            schedule!.Days.SelectMany(d => d.Entries).Count());
    }

    [Fact]
    public async Task SaveDraft_OverLimit_ReturnsBadRequest()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 2);

        using var client = await MethodistClientAsync(factory);

        var request = new SaveDraftRequest
        {
            Lessons = new List<ScheduleEntryRequest>
            {
                new()
                {
                    Date = ScheduleTestData.WeekDate(3),
                    DayOfWeek = 3,
                    LessonId = seed.Lesson1Id,
                    GroupId = seed.Group1Id,
                    TeacherId = seed.Teacher1Id,
                    CabinetId = seed.Cabinet1Id,
                    DisciplineId = seed.Discipline1Id,
                    SemesterNumber = 1
                },
                new()
                {
                    Date = ScheduleTestData.WeekDate(4),
                    DayOfWeek = 4,
                    LessonId = seed.Lesson2Id,
                    GroupId = seed.Group1Id,
                    TeacherId = seed.Teacher1Id,
                    CabinetId = seed.Cabinet1Id,
                    DisciplineId = seed.Discipline1Id,
                    SemesterNumber = 1
                }
            }
        };

        var response = await client.PostAsJsonAsync("api/schedule/save-draft", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await ApiTestHelpers.ReadJsonAsync(response);
        Assert.Contains("Превышен лимит часов", body.GetProperty("message").GetString());
        Assert.Equal(0, await CountEntriesAsync(factory));
    }

    [Fact]
    public async Task SaveDraft_WithConflictInsideBatch_ReturnsConflict()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);

        using var client = await MethodistClientAsync(factory);

        var request = new SaveDraftRequest
        {
            Lessons = new List<ScheduleEntryRequest>
            {
                new()
                {
                    Date = ScheduleTestData.WeekDate(3),
                    DayOfWeek = 3,
                    LessonId = seed.Lesson1Id,
                    GroupId = seed.Group1Id,
                    TeacherId = seed.Teacher1Id,
                    CabinetId = seed.Cabinet1Id,
                    DisciplineId = seed.Discipline1Id,
                    SemesterNumber = 1
                },
                new()
                {
                    Date = ScheduleTestData.WeekDate(3),
                    DayOfWeek = 3,
                    LessonId = seed.Lesson1Id,
                    GroupId = seed.Group1Id,
                    TeacherId = seed.Teacher2Id,
                    CabinetId = seed.Cabinet2Id,
                    DisciplineId = seed.Discipline2Id,
                    SemesterNumber = 1
                }
            }
        };

        var response = await client.PostAsJsonAsync("api/schedule/save-draft", request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ScheduleConflictResponse>();
        Assert.NotNull(body);
        Assert.Contains(body!.Conflicts, c => c.Type == "group");
        Assert.Equal(0, await CountEntriesAsync(factory));
    }

    [Fact]
    public async Task SaveDraft_WithConflictAcrossSemesters_ReturnsConflict()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id,
            seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id, semesterNumber: 1);

        using var client = await MethodistClientAsync(factory);

        var request = new SaveDraftRequest
        {
            Lessons = new List<ScheduleEntryRequest>
            {
                new()
                {
                    Date = ScheduleTestData.WeekDate(3),
                    DayOfWeek = 3,
                    LessonId = seed.Lesson1Id,
                    GroupId = seed.Group2Id,
                    TeacherId = seed.Teacher1Id,
                    CabinetId = seed.Cabinet2Id,
                    DisciplineId = seed.Discipline1Id,
                    SemesterNumber = 2
                }
            }
        };

        var response = await client.PostAsJsonAsync("api/schedule/save-draft", request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ScheduleConflictResponse>();
        Assert.NotNull(body);
        Assert.Contains(body!.Conflicts, c => c.Type == "teacher");
        Assert.Equal(1, await CountEntriesAsync(factory));
    }

    [Fact]
    public async Task GenerateDraft_AsStudent_IsForbidden()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);

        using var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "student");
        client.WithBearer(auth.AccessToken);

        var response = await client.PostAsJsonAsync("api/schedule/generate-draft", new
        {
            groupId = seed.Group1Id,
            semesterNumber = 1
        });

        ApiTestHelpers.AssertForbidden(response);
    }

    private static ScheduleEntryRequest ToRequest(GeneratedLessonDto lesson) => new()
    {
        Date = lesson.Date,
        DayOfWeek = lesson.DayOfWeek,
        LessonId = lesson.LessonId,
        GroupId = lesson.GroupId,
        TeacherId = lesson.TeacherId,
        CabinetId = lesson.CabinetId,
        DisciplineId = lesson.DisciplineId,
        SemesterNumber = lesson.SemesterNumber
    };

    private static async Task<int> CountEntriesAsync(ApiFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.ScheduleEntries.CountAsync();
    }

    private static async Task<HttpClient> MethodistClientAsync(ApiFactory factory)
    {
        var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "methodist");
        client.WithBearer(auth.AccessToken);
        return client;
    }
}
