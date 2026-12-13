using System.Net;
using System.Net.Http.Json;
using API_ARK.DTOs;

namespace ARK_Tests;

/// <summary>
/// Нагрузка преподавателей: закрепление дисциплин плана за преподавателем
/// и фильтрация списка преподавателей в редакторе расписания.
/// </summary>
public class WorkloadsApiTests
{
    [Fact]
    public async Task CreateWorkload_FiltersTeachersByDiscipline()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var curriculumId = await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 4);

        using var client = await MethodistClientAsync(factory);

        var response = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = seed.Teacher1Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<WorkloadDto>();
        Assert.NotNull(created);
        Assert.Equal(seed.Teacher1Id, created!.TeacherId);
        Assert.Equal(seed.Discipline1Id, created.DisciplineId);
        Assert.Equal("Математика", created.DisciplineName);

        var all = await client.GetFromJsonAsync<List<TeacherLookup>>("api/lookups/teachers");
        Assert.NotNull(all);
        var totalTeachers = all!.Count;
        Assert.True(totalTeachers >= 2);

        var filtered = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline1Id}");
        Assert.NotNull(filtered);
        Assert.Contains(filtered!, teacher => teacher.Id == seed.Teacher1Id);

        // Закреплённый преподаватель не должен предлагаться для чужой дисциплины.
        var otherDiscipline = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline2Id}");
        Assert.NotNull(otherDiscipline);
        Assert.DoesNotContain(otherDiscipline!, teacher => teacher.Id == seed.Teacher1Id);
        Assert.Contains(otherDiscipline!, teacher => teacher.Id == seed.Teacher2Id);

        var delete = await client.DeleteAsync($"api/workloads/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        var afterDelete = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline2Id}");
        Assert.NotNull(afterDelete);
        Assert.Equal(totalTeachers, afterDelete!.Count);
    }

    [Fact]
    public async Task BoundTeacher_CannotBeScheduledForAnotherDiscipline()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var curriculumId = await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 4);

        using var client = await MethodistClientAsync(factory);

        var workload = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = seed.Teacher1Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId
        });
        Assert.Equal(HttpStatusCode.Created, workload.StatusCode);

        var request = new ScheduleEntryRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            DayOfWeek = 3,
            LessonId = seed.Lesson1Id,
            GroupId = seed.Group1Id,
            TeacherId = seed.Teacher1Id,
            CabinetId = seed.Cabinet1Id,
            DisciplineId = seed.Discipline2Id,
            SemesterNumber = 1
        };

        var response = await client.PostAsJsonAsync("api/schedule", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("не закреплён", body);

        request.DisciplineId = seed.Discipline1Id;
        var allowed = await client.PostAsJsonAsync("api/schedule", request);
        Assert.Equal(HttpStatusCode.Created, allowed.StatusCode);
    }

    [Fact]
    public async Task CreateWorkload_ReturnsAllTeachersWhenDisciplineHasNoBinding()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);

        using var client = ApiTestHelpers.CreateClient(factory);

        var teachers = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline2Id}");

        Assert.NotNull(teachers);
        Assert.True(teachers!.Count >= 2);
    }

    [Fact]
    public async Task CreateWorkload_Duplicate_ReturnsConflict()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);

        using var client = await MethodistClientAsync(factory);

        var request = new WorkloadRequest
        {
            TeacherId = seed.Teacher1Id,
            DisciplineId = seed.Discipline1Id
        };

        var first = await client.PostAsJsonAsync("api/workloads", request);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var second = await client.PostAsJsonAsync("api/workloads", request);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    private static async Task<HttpClient> MethodistClientAsync(ApiFactory factory)
    {
        var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "methodist");
        client.WithBearer(auth.AccessToken);
        return client;
    }

    private sealed record TeacherLookup(int Id, string FullName);
}
