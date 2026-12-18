using System.Net;
using System.Net.Http.Json;
using API_ARK.DTOs;
using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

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

    [Fact]
    public async Task WorkloadCurriculumName_UsesSpecializationCodeInsteadOfId()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var curriculumId = await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 4);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var curriculum = await db.Curricula.SingleAsync(c => c.Id == curriculumId);
            curriculum.Name = null;
            await db.SaveChangesAsync();
        }

        using var client = await MethodistClientAsync(factory);

        var response = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = seed.Teacher1Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var expected = $"09.02.07 · {seed.AdmissionYear}";
        var created = await response.Content.ReadFromJsonAsync<WorkloadDto>();
        Assert.NotNull(created);
        Assert.Equal(expected, created!.CurriculumName);

        var list = await client.GetFromJsonAsync<List<WorkloadDto>>("api/workloads");
        Assert.NotNull(list);
        var listed = Assert.Single(list!);
        Assert.Equal(expected, listed.CurriculumName);
    }

    [Fact]
    public async Task WorkloadBinding_OverridesSpecializationInLookupAndSchedule()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var other = await AddGroupWithOtherSpecializationAsync(factory, seed);

        using var client = await MethodistClientAsync(factory);

        var specialization = await client.PostAsJsonAsync("api/workloads/specializations",
            new TeacherSpecializationRequest
            {
                TeacherId = seed.Teacher1Id,
                SpecializationId = seed.SpecializationId
            });
        Assert.Equal(HttpStatusCode.Created, specialization.StatusCode);

        var workload = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = seed.Teacher1Id,
            DisciplineId = seed.Discipline1Id
        });
        Assert.Equal(HttpStatusCode.Created, workload.StatusCode);

        // Явное закрепление дисциплины важнее допуска по специальности.
        var teachers = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline1Id}&groupId={other.GroupId}");
        Assert.NotNull(teachers);
        Assert.Contains(teachers!, teacher => teacher.Id == seed.Teacher1Id);

        var request = new ScheduleEntryRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            DayOfWeek = 3,
            LessonId = seed.Lesson1Id,
            GroupId = other.GroupId,
            TeacherId = seed.Teacher1Id,
            CabinetId = seed.Cabinet1Id,
            DisciplineId = seed.Discipline1Id,
            SemesterNumber = 1
        };

        var response = await client.PostAsJsonAsync("api/schedule", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task GenerateDraft_UsesWorkloadBoundTeacherOutsideSpecialization()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var other = await AddGroupWithOtherSpecializationAsync(factory, seed);
        var curriculumId = await ScheduleTestData.AddCurriculumAsync(
            factory, other.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 4);

        using var client = await MethodistClientAsync(factory);

        foreach (var teacherId in new[] { seed.Teacher1Id, seed.Teacher2Id })
        {
            var specialization = await client.PostAsJsonAsync("api/workloads/specializations",
                new TeacherSpecializationRequest
                {
                    TeacherId = teacherId,
                    SpecializationId = seed.SpecializationId
                });
            Assert.Equal(HttpStatusCode.Created, specialization.StatusCode);
        }

        var workload = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = seed.Teacher1Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId
        });
        Assert.Equal(HttpStatusCode.Created, workload.StatusCode);

        var response = await client.PostAsJsonAsync("api/schedule/generate-draft", new
        {
            groupId = other.GroupId,
            semesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var draft = await response.Content.ReadFromJsonAsync<GenerateDraftResponse>();
        Assert.NotNull(draft);
        Assert.Empty(draft!.FailedLessons);
        Assert.Equal(2, draft.GeneratedLessons.Count);
        Assert.All(draft.GeneratedLessons, lesson =>
            Assert.Equal(seed.Teacher1Id, lesson.TeacherId));
    }

    [Fact]
    public async Task TeacherSpecialization_FiltersTeachersByGroupSpecialization()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var other = await AddGroupWithOtherSpecializationAsync(factory, seed);
        var otherGroupId = other.GroupId;

        using var client = await MethodistClientAsync(factory);

        var created = await client.PostAsJsonAsync("api/workloads/specializations",
            new TeacherSpecializationRequest
            {
                TeacherId = seed.Teacher1Id,
                SpecializationId = seed.SpecializationId
            });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var binding = await created.Content.ReadFromJsonAsync<TeacherSpecializationDto>();
        Assert.NotNull(binding);
        Assert.Equal(seed.Teacher1Id, binding!.TeacherId);
        Assert.Equal(seed.SpecializationId, binding.SpecializationId);

        var duplicate = await client.PostAsJsonAsync("api/workloads/specializations",
            new TeacherSpecializationRequest
            {
                TeacherId = seed.Teacher1Id,
                SpecializationId = seed.SpecializationId
            });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var byTeacher = await client.GetFromJsonAsync<List<TeacherSpecializationDto>>(
            $"api/workloads/specializations?teacherId={seed.Teacher1Id}");
        Assert.NotNull(byTeacher);
        Assert.Single(byTeacher!);

        var allowed = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline1Id}&groupId={seed.Group1Id}");
        Assert.NotNull(allowed);
        Assert.Contains(allowed!, teacher => teacher.Id == seed.Teacher1Id);

        var blocked = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline1Id}&groupId={otherGroupId}");
        Assert.NotNull(blocked);
        Assert.DoesNotContain(blocked!, teacher => teacher.Id == seed.Teacher1Id);

        var delete = await client.DeleteAsync(
            $"api/workloads/specializations/{binding.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        var afterDelete = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline1Id}&groupId={otherGroupId}");
        Assert.NotNull(afterDelete);
        Assert.Contains(afterDelete!, teacher => teacher.Id == seed.Teacher1Id);
    }

    [Fact]
    public async Task TeacherSpecialization_BlocksSchedulingForAnotherSpecialization()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var other = await AddGroupWithOtherSpecializationAsync(factory, seed);
        var otherGroupId = other.GroupId;

        using var client = await MethodistClientAsync(factory);

        var created = await client.PostAsJsonAsync("api/workloads/specializations",
            new TeacherSpecializationRequest
            {
                TeacherId = seed.Teacher1Id,
                SpecializationId = seed.SpecializationId
            });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var request = new ScheduleEntryRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            DayOfWeek = 3,
            LessonId = seed.Lesson1Id,
            GroupId = otherGroupId,
            TeacherId = seed.Teacher1Id,
            CabinetId = seed.Cabinet1Id,
            DisciplineId = seed.Discipline1Id,
            SemesterNumber = 1
        };

        var response = await client.PostAsJsonAsync("api/schedule", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("специальностью", body);

        request.GroupId = seed.Group1Id;
        var allowed = await client.PostAsJsonAsync("api/schedule", request);
        Assert.Equal(HttpStatusCode.Created, allowed.StatusCode);
    }

    [Fact]
    public async Task CreateWorkload_ForSubgroupedDiscipline_DoublesPracticalHours()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var curriculumId = await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 30, labs: 30, isSubgrouped: true);

        using var client = await MethodistClientAsync(factory);

        var request = new WorkloadRequest
        {
            TeacherId = seed.Teacher1Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId,
            GroupId = seed.Group1Id,
            TotalQuantityHours = 30
        };

        var response = await client.PostAsJsonAsync("api/workloads", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.Content.ReadFromJsonAsync<WorkloadDto>();
        Assert.NotNull(created);
        Assert.Equal(60, created!.TotalQuantityHours);
        Assert.True(created.IsSubgrouped);
        Assert.Equal(30, created.PracticalHours);
        Assert.Equal(30, created.BaseHours);
        Assert.Contains("60 ч.", created.HoursLabel);
        Assert.Contains("по подгруппам", created.HoursLabel);

        var list = await client.GetFromJsonAsync<List<WorkloadDto>>(
            $"api/workloads?teacherId={seed.Teacher1Id}");
        Assert.NotNull(list);
        var listed = Assert.Single(list!);
        Assert.Equal(60, listed.TotalQuantityHours);
        Assert.True(listed.IsSubgrouped);
        Assert.Contains("по подгруппам", listed.HoursLabel);

        var teacherResponse = await client.GetAsync(
            $"api/teacher/{seed.Teacher1Id}/disciplines");
        Assert.Equal(HttpStatusCode.OK, teacherResponse.StatusCode);
        var teacherJson = await ApiTestHelpers.ReadJsonAsync(teacherResponse);
        var discipline = teacherJson.GetProperty("disciplines")
            .EnumerateArray()
            .Single(d => d.GetProperty("disciplineId").GetInt32() == seed.Discipline1Id);
        Assert.Equal(60, discipline.GetProperty("totalHours").GetInt32());
        Assert.True(discipline.GetProperty("isSubgrouped").GetBoolean());
        Assert.Contains("по подгруппам", discipline.GetProperty("hoursLabel").GetString());
        Assert.Contains("по подгруппам", discipline.GetProperty("subgroupMarker").GetString());
    }

    [Fact]
    public async Task CreateWorkload_ForNonSubgroupedDiscipline_KeepsPracticalHours()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var curriculumId = await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 30, labs: 30, isSubgrouped: false);

        using var client = await MethodistClientAsync(factory);

        var response = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = seed.Teacher1Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId,
            GroupId = seed.Group1Id,
            TotalQuantityHours = 30
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<WorkloadDto>();
        Assert.NotNull(created);
        Assert.Equal(30, created!.TotalQuantityHours);
        Assert.False(created.IsSubgrouped);
        Assert.Equal("30 ч.", created.HoursLabel);
        Assert.DoesNotContain("по подгруппам", created.HoursLabel);
        Assert.Equal(string.Empty, created.SubgroupMarker);
    }

    [Fact]
    public async Task GetWorkloads_ReflectsCurriculumSubgroupFlagChanges()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var curriculumId = await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 30, labs: 30, isSubgrouped: false);

        using var client = await MethodistClientAsync(factory);

        var createdResponse = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = seed.Teacher1Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId,
            GroupId = seed.Group1Id
        });
        Assert.Equal(HttpStatusCode.Created, createdResponse.StatusCode);

        var before = Assert.Single(
            (await client.GetFromJsonAsync<List<WorkloadDto>>("api/workloads"))!);
        Assert.Equal(30, before.TotalQuantityHours);
        Assert.False(before.IsSubgrouped);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var item = await db.CurriculumItems.SingleAsync(i =>
                i.CurriculumId == curriculumId && i.DisciplineId == seed.Discipline1Id);
            item.IsSubgrouped = true;
            await db.SaveChangesAsync();
        }

        var after = Assert.Single(
            (await client.GetFromJsonAsync<List<WorkloadDto>>("api/workloads"))!);
        Assert.Equal(60, after.TotalQuantityHours);
        Assert.True(after.IsSubgrouped);
        Assert.Contains("по подгруппам", after.HoursLabel);
    }

    private static async Task<(int GroupId, int SpecializationId)> AddGroupWithOtherSpecializationAsync(
        ApiFactory factory,
        ScheduleSeed seed)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var source = await db.Groups.AsNoTracking().FirstAsync(g => g.Id == seed.Group1Id);
        var specialization = new Specialization
        {
            CodeSpecialization = "09.02.11",
            NameSpecialization = "Сетевое и системное администрирование"
        };
        var group = new Group
        {
            NumberGroup = "100",
            CorpusId = seed.CorpusId,
            CourseId = source.CourseId,
            YearAdmission = source.YearAdmission,
            Specialization = specialization
        };

        db.Groups.Add(group);
        await db.SaveChangesAsync();
        return (group.Id, specialization.Id);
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
